#!/usr/bin/env python3
"""Build Awam desktop-pet animated WebP clips from MIT-licensed source animations.

Source clips: Bai-Cute/big-blue-fish-desktop-pet assets/fish (original 1280x720
black-background animations, or the 640x360 compat WebMs; see Assets/Pet/Anims/LICENSE.txt,
MIT, Copyright (c) 2026 PC2005-cloud).

The black backdrop is chroma-keyed to a clean anti-aliased matte and the edge colors are
decontaminated before premultiplied-alpha Lanczos downscaling, so no black fringe remains
around the character on light backgrounds. Transparent pixels are color-bled before lossy
WebP encoding so chroma subsampling cannot pull black into the silhouette. Awam's own
AwAUI Image pipeline plays the animated WebP (no WebView / GStreamer / ffmpeg runtime
dependency in the app).

Requires: Python 3 + Pillow + numpy + imageio-ffmpeg (or ffmpeg on PATH).
Usage: python tools/build-pet-anims.py --src artifacts/refs/bigblue-anims
"""
from __future__ import annotations

import argparse
import re
import shutil
import subprocess
from pathlib import Path

import numpy as np
from PIL import Image

try:
    import imageio_ffmpeg
except Exception:  # pragma: no cover
    imageio_ffmpeg = None

CELL_W, CELL_H = 220, 208
BOTTOM_PAD = 4
WEBP_QUALITY = 80
ALPHA_QUALITY = 100

# clip -> (high-res source stem, compat source stem, start seconds, duration seconds,
#          output fps, WebP loop count)
CLIPS = {
    "idle": ("待机呼吸休闲", "idle", 0.0, 10.0, 8, 0),
    "walk": ("螃蟹走路", "walk", 1.2, 6.6, 10, 0),
    "float": ("原地漂浮踏步", "float", 0.0, 10.0, 8, 0),
    "wave": ("点击回应-元气挥手", "wave", 2.5, 2.3, 12, 1),
    "happy": ("点击回应-开心跃动", "happy", 3.2, 2.8, 12, 1),
    "drag": ("被鼠标拖拽悬空反馈", "drag", 0.4, 5.0, 10, 0),
    "think": ("工作状态-思考冒泡", "think", 0.0, 10.0, 8, 0),
}


def find_ffmpeg() -> str:
    if imageio_ffmpeg is not None:
        try:
            return imageio_ffmpeg.get_ffmpeg_exe()
        except Exception:
            pass
    exe = shutil.which("ffmpeg")
    if exe:
        return exe
    raise RuntimeError("ffmpeg not found; pip install imageio-ffmpeg or install ffmpeg")


def probe_size(ffmpeg: str, path: Path) -> tuple[int, int]:
    result = subprocess.run(
        [ffmpeg, "-hide_banner", "-i", str(path)],
        stdout=subprocess.PIPE, stderr=subprocess.PIPE, check=False,
    )
    text = result.stderr.decode("utf-8", "replace")
    match = re.search(r"(\d{2,5})x(\d{2,5})", text)
    if not match:
        raise RuntimeError(f"could not determine video size for {path}")
    return int(match.group(1)), int(match.group(2))


def read_frames(ffmpeg: str, path: Path, start: float, dur: float, fps: int) -> np.ndarray:
    raw = subprocess.run(
        [ffmpeg, "-hide_banner", "-loglevel", "error", "-ss", str(start), "-t", str(dur),
         "-i", str(path), "-vf", f"fps={fps}", "-f", "rawvideo", "-pix_fmt", "rgb24", "-"],
        stdout=subprocess.PIPE, check=True,
    ).stdout
    width, height = probe_size(ffmpeg, path)
    frame_bytes = width * height * 3
    if not raw or len(raw) % frame_bytes != 0:
        raise RuntimeError(f"unexpected frame data size for {path}: {len(raw)} bytes")
    frames = np.frombuffer(raw, np.uint8).reshape(-1, height, width, 3)
    return frames


def box_sum(values: np.ndarray, radius: int = 1) -> np.ndarray:
    padded = np.pad(values, ((radius, radius), (radius, radius)), mode="constant")
    out = np.zeros(values.shape, np.float32)
    for dy in range(2 * radius + 1):
        for dx in range(2 * radius + 1):
            out += padded[dy:dy + values.shape[0], dx:dx + values.shape[1]]
    return out


def matte_frame(rgb: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Return decontaminated straight RGB and alpha (0..1) for one black-background frame."""
    arr = rgb.astype(np.float32)
    mx = arr.max(axis=2)
    # Background is pure black; small residual VP9 ringing is removed by two neighbor
    # checks, and isolated 1px holes inside the silhouette are closed.
    mask = mx > 8.0
    for _ in range(2):
        mask = mask & (box_sum(mask.astype(np.float32), 1) >= 2.0)
    mask = mask | ((~mask) & (box_sum(mask.astype(np.float32), 1) >= 7.0))

    # Keep the interior opaque; recover the 1px antialiased ring from its inward neighbors.
    core = mask & (box_sum(mask.astype(np.float32), 1) >= 9.0)
    color = arr.copy()
    known = core.copy()
    for _ in range(3):
        if not (mask & ~known).any():
            break
        acc = np.zeros_like(color)
        weight = np.zeros(mask.shape, np.float32)
        known_pad = np.pad(known.astype(np.float32), 1, mode="constant")
        color_pad = np.pad(color * known[..., None], ((1, 1), (1, 1), (0, 0)), mode="constant")
        for dy in range(3):
            for dx in range(3):
                w = known_pad[dy:dy + mask.shape[0], dx:dx + mask.shape[1]]
                acc += color_pad[dy:dy + mask.shape[0], dx:dx + mask.shape[1], :]
                weight += w
        fill = (~known) & (weight > 0) & mask
        color[fill] = acc[fill] / weight[fill, None]
        known |= fill

    alpha = core.astype(np.float32)
    boundary = mask & ~core
    norm2 = (color * color).sum(axis=2)
    projection = (arr * color).sum(axis=2) / np.maximum(norm2, 1.0)
    valid = boundary & (norm2 > 600.0)
    alpha[valid] = np.clip(projection[valid], 0.0, 1.0)
    alpha[boundary & ~valid] = 1.0
    # Use clean inward color for the antialiased ring; interior keeps its original pixels.
    out_rgb = np.where(core[..., None], arr, color)
    return out_rgb, alpha


def premultiplied_resize(rgb: np.ndarray, alpha: np.ndarray, size: tuple[int, int]) -> np.ndarray:
    channels = []
    for c in range(3):
        ch = Image.fromarray(rgb[..., c] * alpha, mode="F").resize(size, Image.Resampling.LANCZOS)
        channels.append(np.asarray(ch, dtype=np.float32))
    alpha_resized = Image.fromarray(alpha * 255.0, mode="F").resize(size, Image.Resampling.LANCZOS)
    out_alpha = np.clip(np.asarray(alpha_resized, dtype=np.float32), 0.0, 255.0)
    out = np.zeros((size[1], size[0], 4), np.float32)
    safe = np.maximum(out_alpha, 1.0)
    for c in range(3):
        out[..., c] = np.clip(channels[c] * 255.0 / safe, 0.0, 255.0)
    out[..., 3] = out_alpha
    return out


def bleed_rgb(rgba: np.ndarray, iterations: int = 8) -> np.ndarray:
    """Fill RGB of transparent pixels with nearby visible color to prevent WebP chroma bleed."""
    rgb = rgba[..., :3].copy()
    alpha = rgba[..., 3]
    known = alpha > 16.0
    for _ in range(iterations):
        if known.all():
            break
        known_pad = np.pad(known.astype(np.float32), 1, mode="constant")
        rgb_pad = np.pad(rgb * known[..., None], ((1, 1), (1, 1), (0, 0)), mode="constant")
        acc = np.zeros_like(rgb)
        weight = np.zeros(alpha.shape, np.float32)
        for dy in range(3):
            for dx in range(3):
                acc += rgb_pad[dy:dy + alpha.shape[0], dx:dx + alpha.shape[1], :]
                weight += known_pad[dy:dy + alpha.shape[0], dx:dx + alpha.shape[1]]
        fill = (~known) & (weight > 0)
        if not fill.any():
            break
        rgb[fill] = acc[fill] / weight[fill, None]
        known |= fill
    if not known.all():
        mean = rgb[alpha > 16.0].mean(axis=0) if (alpha > 16.0).any() else np.array([128.0, 128.0, 128.0])
        rgb[~known] = mean
    return rgb


def build_clip(ffmpeg: str, src_dir: Path, out_dir: Path, name: str, cfg) -> tuple[int, int]:
    hi_stem, compat_stem, start, dur, fps, loop = cfg
    high = src_dir / f"{hi_stem}.webm"
    compat = src_dir / f"{compat_stem}.webm"
    if high.exists():
        src, scale = high, 0.31
    elif compat.exists():
        src, scale = compat, 0.625
    else:
        raise FileNotFoundError(f"missing source animation for {name}: {high} or {compat}")
    frames = read_frames(ffmpeg, src, start, dur, fps)

    # Find the union foreground box from raw frames (cheap threshold check), then matte
    # only the cropped character area.
    raw_mask = frames.max(axis=3) > 8
    union = raw_mask.any(axis=0)
    ys, xs = np.where(union)
    if len(xs) == 0:
        raise ValueError(f"{name}: source clip has no visible foreground")
    margin = 6
    x0 = max(0, int(xs.min()) - margin)
    y0 = max(0, int(ys.min()) - margin)
    x1 = min(frames.shape[2], int(xs.max()) + 1 + margin)
    y1 = min(frames.shape[1], int(ys.max()) + 1 + margin)
    sw, sh = x1 - x0, y1 - y0
    tw, th = max(1, int(round(sw * scale))), max(1, int(round(sh * scale)))
    if tw > CELL_W - 4 or th > CELL_H - BOTTOM_PAD:
        raise ValueError(f"{name}: scaled clip {tw}x{th} does not fit cell {CELL_W}x{CELL_H}")
    px = (CELL_W - tw) // 2
    py = CELL_H - BOTTOM_PAD - th

    pil_frames: list[Image.Image] = []
    for frame in frames:
        crop = frame[y0:y1, x0:x1]
        rgb, alpha = matte_frame(crop)
        scaled = premultiplied_resize(rgb, alpha, (tw, th))
        cell = np.zeros((CELL_H, CELL_W, 4), np.float32)
        cell[py:py + th, px:px + tw] = scaled
        clean_rgb = bleed_rgb(cell)
        out = np.dstack([np.clip(clean_rgb, 0, 255), cell[..., 3]]).clip(0, 255).astype(np.uint8)
        pil_frames.append(Image.fromarray(out, "RGBA"))

    out = out_dir / f"{name}.webp"
    duration_ms = int(round(1000.0 / fps))
    pil_frames[0].save(
        out,
        save_all=True,
        append_images=pil_frames[1:],
        duration=duration_ms,
        loop=loop,
        quality=WEBP_QUALITY,
        alpha_quality=ALPHA_QUALITY,
        method=4,
        minimize_size=False,
    )
    return len(frames), out.stat().st_size


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--src", default="artifacts/refs/bigblue-anims",
                    help="folder with high-res original or compat <stem>.webm files")
    ap.add_argument("--out", default="src/Awam.App/Assets/Pet/Anims", help="output folder")
    ap.add_argument("--clip", action="append", choices=sorted(CLIPS), help="build only selected clip(s)")
    args = ap.parse_args()
    src_dir = Path(args.src)
    out_dir = Path(args.out)
    out_dir.mkdir(parents=True, exist_ok=True)
    ffmpeg = find_ffmpeg()
    total_bytes = 0
    for name, cfg in CLIPS.items():
        if args.clip and name not in args.clip:
            continue
        frames, size = build_clip(ffmpeg, src_dir, out_dir, name, cfg)
        total_bytes += size
        print(f"{name:6s}: {frames:3d} frames -> {size / 1024:7.1f} KiB")
    print(f"total: {total_bytes / 1024:.1f} KiB")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
