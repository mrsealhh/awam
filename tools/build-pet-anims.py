#!/usr/bin/env python3
"""Build Awam desktop-pet animated WebP clips from MIT-licensed source animations.

Source clips: Bai-Cute/big-blue-fish-desktop-pet `code/BigBlueFish.Windows/assets/fish/compat/*.webm`
(VP9 640x360 24fps black-background animations; see Assets/Pet/Anims/LICENSE.txt, MIT,
Copyright (c) 2026 PC2005-cloud). Awam chroma-keys the black backdrop to alpha, crops each
clip to a consistent body box, scales all clips identically, composites every frame into
a fixed 220x204 cell anchored bottom-center, and encodes one animated WebP per state via
ffmpeg libwebp_anim. Awam's own AwAUI Image pipeline plays the animated WebP (no WebView /
GStreamer / ffmpeg runtime dependency in the app).

Requires: Python 3 + Pillow + numpy + imageio-ffmpeg (or ffmpeg on PATH).
Usage: python tools/build-pet-anims.py --src artifacts/refs/bigblue-compat
"""
from __future__ import annotations

import argparse
import os
import shutil
import subprocess
import tempfile
from pathlib import Path

import numpy as np
from PIL import Image

try:
    import imageio_ffmpeg
except Exception:  # pragma: no cover
    imageio_ffmpeg = None

SRC_W, SRC_H = 640, 360
CELL_W, CELL_H = 220, 208
SCALE = 0.625
BOTTOM_PAD = 4
KEY_THRESHOLD = 16
WEBP_QUALITY = 72

# clip -> (source compat file stem, start seconds, duration seconds, output fps, loop count)
CLIPS = {
    "idle": ("idle", 0.0, 10.0, 8, 0),
    "walk": ("walk", 1.2, 6.6, 10, 0),
    "float": ("float", 0.0, 10.0, 8, 0),
    "wave": ("wave", 2.5, 2.3, 12, 1),
    "happy": ("happy", 3.2, 2.8, 12, 1),
    "drag": ("drag", 0.4, 5.0, 10, 0),
    "think": ("think", 0.0, 10.0, 8, 0),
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


def read_frames(ffmpeg: str, path: Path, start: float, dur: float, fps: int) -> np.ndarray:
    raw = subprocess.run(
        [ffmpeg, "-hide_banner", "-loglevel", "error", "-ss", str(start), "-t", str(dur),
         "-i", str(path), "-vf", f"fps={fps}", "-f", "rawvideo", "-pix_fmt", "rgb24", "-"],
        stdout=subprocess.PIPE, check=True,
    ).stdout
    frames = np.frombuffer(raw, np.uint8)
    return frames.reshape(-1, SRC_H, SRC_W, 3)


def key_black(rgb: np.ndarray) -> np.ndarray:
    """Chroma-key the black backdrop to straight-alpha RGBA for a batch of RGB frames."""
    mx = rgb.max(axis=3)
    alpha = np.where(mx > KEY_THRESHOLD, 255, 0).astype(np.uint8)
    return np.concatenate([rgb, alpha[..., None]], axis=3)


def premultiplied_resize(rgba: np.ndarray, size: tuple[int, int]) -> Image.Image:
    """Downscale straight RGBA with premultiplied filtering to avoid black edge halos."""
    arr = rgba.astype(np.float32)
    a = arr[..., 3:4] / 255.0
    prem = arr[..., :3] * a
    # Pillow handles fractional float arrays only via F mode; resize each channel via L.
    channels = []
    for c in range(3):
        ch = Image.fromarray(prem[..., c], mode="F").resize(size, Image.Resampling.LANCZOS)
        channels.append(np.asarray(ch, dtype=np.float32))
    ach = Image.fromarray((a[..., 0] * 255.0), mode="F").resize(size, Image.Resampling.LANCZOS)
    a_out = np.clip(np.asarray(ach, dtype=np.float32), 0.0, 255.0)
    out = np.zeros((size[1], size[0], 4), dtype=np.float32)
    safe = np.maximum(a_out, 1.0)
    for c in range(3):
        out[..., c] = np.clip(channels[c] * 255.0 / safe, 0.0, 255.0)
    out[..., 3] = a_out
    return Image.fromarray(np.clip(out + 0.5, 0, 255).astype(np.uint8), "RGBA")


def build_clip(ffmpeg: str, src_dir: Path, out_dir: Path, name: str, cfg) -> tuple[int, int]:
    stem, start, dur, fps, loop = cfg
    src = src_dir / f"{stem}.webm"
    if not src.exists():
        raise FileNotFoundError(f"missing source animation: {src}")
    rgb = read_frames(ffmpeg, src, start, dur, fps)
    rgba = key_black(rgb)
    mask = rgba[..., 3] > 0
    ys, xs = np.where(mask.any(axis=0))
    x0, y0, x1, y1 = int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1
    # tiny safety margin keeps downscale filter from clipping edge pixels
    x0, y0 = max(0, x0 - 2), max(0, y0 - 2)
    x1, y1 = min(SRC_W, x1 + 2), min(SRC_H, y1 + 2)
    sw, sh = x1 - x0, y1 - y0
    tw, th = max(1, int(round(sw * SCALE))), max(1, int(round(sh * SCALE)))
    if tw > CELL_W - 4 or th > CELL_H - BOTTOM_PAD:
        raise ValueError(f"{name}: scaled clip {tw}x{th} does not fit cell {CELL_W}x{CELL_H}")
    px = (CELL_W - tw) // 2
    py = CELL_H - BOTTOM_PAD - th
    with tempfile.TemporaryDirectory(prefix=f"awam-pet-{name}-") as tmp:
        tmp_path = Path(tmp)
        for i in range(len(rgba)):
            cropped = rgba[i, y0:y1, x0:x1]
            scaled = premultiplied_resize(cropped, (tw, th))
            cell = Image.new("RGBA", (CELL_W, CELL_H), (0, 0, 0, 0))
            cell.alpha_composite(scaled, (px, py))
            cell.save(tmp_path / f"f_{i:04d}.png")
        out = out_dir / f"{name}.webp"
        subprocess.run(
            [ffmpeg, "-hide_banner", "-loglevel", "error", "-y",
             "-framerate", str(fps), "-i", str(tmp_path / "f_%04d.png"),
             "-c:v", "libwebp_anim", "-lossless", "0", "-q:v", str(WEBP_QUALITY),
             "-compression_level", "6", "-loop", str(loop), "-pix_fmt", "yuva420p", str(out)],
            check=True,
        )
    return len(rgba), out.stat().st_size


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--src", default="artifacts/refs/bigblue-compat", help="folder with compat <stem>.webm files")
    ap.add_argument("--out", default="src/Awam.App/Assets/Pet/Anims", help="output folder")
    args = ap.parse_args()
    src_dir = Path(args.src)
    out_dir = Path(args.out)
    out_dir.mkdir(parents=True, exist_ok=True)
    ffmpeg = find_ffmpeg()
    total_bytes = 0
    for name, cfg in CLIPS.items():
        frames, size = build_clip(ffmpeg, src_dir, out_dir, name, cfg)
        total_bytes += size
        print(f"{name:6s}: {frames:3d} frames -> {size/1024:7.1f} KiB")
    print(f"total: {total_bytes/1024:.1f} KiB")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
