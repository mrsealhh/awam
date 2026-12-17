[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$ArgusResult,
    [string]$ArgusCommit = 'not-recorded-in-result.json',
    [string]$OutputPath = 'artifacts/awam-argus-performance-comparison.html',
    [string]$AwamBenchOutput = 'artifacts/awam-bench-comparison.txt'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
Push-Location $repo
try {
    $argusPath = (Resolve-Path $ArgusResult).Path
    $argus = Get-Content -LiteralPath $argusPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($argus.measurementVersion -ne 3 -or -not $argus.summaries) {
        throw 'Argus result must be a successful scripts/perf-native.mjs result.json (measurementVersion 3).'
    }

    $benchLines = & dotnet run --project tools/Awam.Bench -c Release -- all 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Awam.Bench failed with exit code $LASTEXITCODE." }
    $benchText = ($benchLines | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine
    $benchFullPath = Join-Path $repo $AwamBenchOutput
    New-Item -ItemType Directory -Force (Split-Path -Parent $benchFullPath) | Out-Null
    [IO.File]::WriteAllText($benchFullPath, $benchText, [Text.UTF8Encoding]::new($false))

    $sampler = [regex]::Match($benchText, 'WindowsSystemSampler\.Sample x\d+.*?:\s*([\d.]+) ms/sample,\s*([\d,]+) B/sample allocated, avg-processes=([\d,]+)')
    $pdh = [regex]::Match($benchText, 'PDH\.Sample 1-in-4 GPU x\d+:\s*([\d.]+) ms/sample,\s*([\d,]+) B/sample allocated')
    if (-not $sampler.Success) { throw 'Could not parse the live Windows sampler line from Awam.Bench output.' }
    if (-not $pdh.Success) { throw 'Could not parse the PDH profile line from Awam.Bench output.' }

    $argusScenes = @($argus.summaries | ForEach-Object {
        [ordered]@{
            name = [string]$_.tag
            cpuMsPerSecond = [math]::Round([double]$_.cpuMsPerSecond, 2)
            cpuPercent = [math]::Round([double]$_.cpuPercent, 4)
            privateMiB = [math]::Round([double]$_.privateMiB, 2)
            workingSetMiB = [math]::Round([double]$_.workingSetMiB, 2)
            gpuBusiestEnginePercent = if ($null -eq $_.gpuBusiestEnginePercent) { $null } else { [math]::Round([double]$_.gpuBusiestEnginePercent, 3) }
            systemBusyPercent = if ($null -eq $_.systemBusyPercent) { $null } else { [math]::Round([double]$_.systemBusyPercent, 2) }
        }
    })
    $awamBench = [ordered]@{
        samplerMs = [double]$sampler.Groups[1].Value
        allocatedBytes = [long](($sampler.Groups[2].Value) -replace ',', '')
        processCount = [int](($sampler.Groups[3].Value) -replace ',', '')
        pdhMs = [double]$pdh.Groups[1].Value
        pdhAllocatedBytes = [long](($pdh.Groups[2].Value) -replace ',', '')
        processViewListNs = if ($benchText -match 'ProcessViewLogic\(List, sort CPU, 640 rows, 4 columns\):\s*([\d,]+) ns/call') { [long](($Matches[1]) -replace ',', '') } else { $null }
        processViewAppsNs = if ($benchText -match 'ProcessViewLogic\(Apps, filter\+"chrome", sort CPU, 640 rows\):\s*([\d,]+) ns/call') { [long](($Matches[1]) -replace ',', '') } else { $null }
        historyAppendNs = if ($benchText -match 'HistoryStore\.AppendMany\(100,000\):\s*[\d.]+ ms =>\s*([\d.]+) ns/sample') { [double]$Matches[1] } else { $null }
        historyShortNs = if ($benchText -match 'HistoryStore\.Query\(60s window, 240 buckets\):\s*([\d,]+) ns/query') { [long](($Matches[1]) -replace ',', '') } else { $null }
        historyLongMs = if ($benchText -match 'HistoryStore\.Query\(24 h window.*?:\s*([\d.]+) ms/query') { [double]$Matches[1] } else { $null }
    }

    $measurement = [ordered]@{
        generatedAt = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss zzz')
        machine = [System.Runtime.InteropServices.RuntimeInformation]::OSDescription
        awamCommit = (git rev-parse HEAD).Trim()
        argusCommit = $ArgusCommit
        argusResultPath = $argusPath
        argusRunLabel = [string]$argus.label
        argusExecutableSha256 = [string]$argus.sha256
        argusBuild = 'Caller-supplied Argus build; source commit supplied with -ArgusCommit.'
        requestedClient = $argus.requestedClient
        captureEnabled = [bool]$argus.captureEnabled
        captureReady = [bool]$argus.captureReady
        awamBench = $awamBench
        argusScenes = $argusScenes
        comparisonStatus = 'not-paired'
        limitations = @(
            'AWAM Awam.Bench probes and Argus window-probe scenes have different scopes; their values are shown separately, not ranked.',
            'A valid UI A/B requires an AWAM-specific layout/control adapter, identical fixture, window/DPI/render settings, and alternating repeated runs.',
            'Frame/FPS/P95 are omitted when Windows Graphics Capture is unavailable or captureReady is false.'
        )
    }
    $dataJson = $measurement | ConvertTo-Json -Depth 8 -Compress
    $dataJson = $dataJson.Replace('</', '<\/')
    $html = @'
<!doctype html>
<html lang="zh-CN"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>AWAM × Argus 本机性能评测</title>
<style>
:root{--bg:#0d1117;--plot:#151a21;--panel:#11161e;--ink:#d9e0e8;--muted:#8b949e;--grid:#29313c;--line:#252d38;--awam:#10b981;--argus:#f97316;--public:#3b82f6}*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--ink);font:14px/1.6 "Segoe UI","Microsoft YaHei",sans-serif}.wrap{max-width:1360px;margin:auto;padding:28px 24px 60px}header{padding:27px 30px;border:1px solid #252d38;border-radius:12px;background:linear-gradient(135deg,#121820,#10151c)}h1{font-size:28px;margin:6px 0}.sub{color:#9ca7b3;max-width:940px}.tag{display:inline-block;padding:3px 9px;border:1px solid #303945;border-radius:99px;color:#aeb8c4;font-size:11px;margin-right:6px}.grid{display:grid;grid-template-columns:repeat(4,1fr);gap:12px;margin:16px 0}.kpi,.card,.chart-card{background:var(--panel);border:1px solid var(--line);border-radius:10px;padding:17px}.kpi b{display:block;font-size:24px;margin:4px 0}.kpi small,.muted{color:var(--muted)}section{margin-top:18px}.card h2{font-size:19px;margin:0 0 12px}.card h2:before{content:"";display:inline-block;width:4px;height:17px;background:var(--awam);margin-right:9px;vertical-align:-3px;border-radius:2px}table{width:100%;border-collapse:collapse;background:#0e131a}th,td{text-align:left;padding:9px 10px;border-bottom:1px solid #242c36;vertical-align:top}th{background:#171d25;color:#b5c0cc;font-size:12px}td{color:#d0d7de}.note{border-left:3px solid #d99a3d;background:#211c16;padding:12px 15px;border-radius:5px;color:#e6d4b5}code{background:#1b222c;color:#c7d4e2;padding:2px 5px;border-radius:4px;overflow-wrap:anywhere}a{color:#68b6ff}.chart-grid{display:grid;grid-template-columns:1fr 1fr;gap:14px;margin:14px 0}.chart-card{background:var(--plot);border-color:#252c36;padding:16px}.chart-card.wide{grid-column:1/-1}.chart-head{display:flex;justify-content:space-between;gap:12px;margin-bottom:9px}.chart-title{font-size:15px;font-weight:650}.chart-sub,.chart-note{font-size:11px;color:#929da9}.chart-sub{margin-top:2px}.legend{font-size:11px;color:#b6c0ca}.legend span:before{content:"";display:inline-block;width:9px;height:9px;background:var(--awam);margin-right:5px}.legend .argus:before{background:var(--argus)}.chart-scroll{overflow-x:auto}svg.chart{display:block;width:100%;min-width:580px;height:auto}.gline{stroke:var(--grid);stroke-width:1;stroke-dasharray:3 4}.axis{stroke:#67717d;stroke-width:1}.tick{fill:#aeb7c1;font-size:10px}.xlabel{fill:#c6ced8;font-size:10px}.val{font-size:10px;font-weight:700}.bar-a{fill:var(--awam)}.bar-b{fill:var(--argus)}.na{fill:#9aa5b1;font-size:11px}.scene-list{display:grid;grid-template-columns:repeat(3,1fr);gap:10px}.scene{border:1px solid #29323e;background:#141a22;border-radius:7px;padding:12px}.scene b{display:block;margin-bottom:3px}.scene span{font-size:12px;color:#929eaa}.footer{color:var(--muted);font-size:12px;margin-top:22px}@media(max-width:850px){.chart-grid{grid-template-columns:1fr}.chart-card.wide{grid-column:auto}.grid{grid-template-columns:repeat(2,1fr)}.scene-list{grid-template-columns:1fr 1fr}.wrap{padding:14px}}@media(max-width:560px){.scene-list{grid-template-columns:1fr}}
</style></head><body><div class="wrap">
<header><div class="tag">可复现评测 · Windows x64</div><div class="tag">生成时间：__GENERATED__</div><h1>AWAM × Argus 性能评测</h1><div class="sub">AWAM 基准由仓库脚本本机执行；Argus 场景来自调用方提供的官方 window-probe result.json。图表按证据和口径分开展示；没有有效配对数据时不会生成胜负柱。</div></header>
<div class="grid"><div class="kpi"><small>AWAM sampler</small><b>__AWAM_MS__ ms</b><small>__AWAM_PROCS__ 进程 · __AWAM_BYTES__ B/sample</small></div><div class="kpi"><small>AWAM PDH</small><b>__PDH_MS__ ms</b><small>__PDH_BYTES__ B/sample</small></div><div class="kpi"><small>Argus 源码场景</small><b>__ARGUS_COUNT__</b><small>场景单轮；不与 AWAM sampler 排名</small></div><div class="kpi"><small>配对状态</small><b>未配对</b><small>缺 AWAM UI test adapter</small></div></div>
<section class="chart-grid"><div class="chart-card wide"><div class="chart-head"><div><div class="chart-title">Argus 源码各场景进程树 CPU</div><div class="chart-sub">CPU ms/s · 柱高仅表达进程树消耗，不代表 AWAM 相对胜负</div></div><div class="legend"><span class="argus">Argus quick 源码</span></div></div><div class="chart-scroll" id="cpuChart"></div><div class="chart-note">系统忙碌度、探针标签、进程数与构建 SHA-256 见下方数据表/内嵌 JSON。</div></div><div class="chart-card wide"><div class="chart-head"><div><div class="chart-title">Argus 源码各场景 Private Bytes</div><div class="chart-sub">MiB · AWAM 配对值缺失，不画对比系列</div></div></div><div class="chart-scroll" id="memoryChart"></div></div></section>
<section class="card"><h2>1. Argus 源码场景原始汇总</h2><div id="scenes"></div></section>
<section class="card"><h2>2. AWAM 独立 Release 基准</h2><p>进程行构造（640 合成行）：<b>__LIST_NS__ ns/call</b>；应用筛选/排序：<b>__APPS_NS__ ns/call</b>；History append：<b>__APPEND_NS__ ns/sample</b>；History 60s query：<b>__SHORT_NS__ ns</b>；History 24h query：<b>__LONG_MS__ ms</b>。</p><p class="muted">以上来自 Awam.Bench，不是 Argus 同函数/同 UI 数据场景；不得据此横向排位。</p></section>
<section class="card"><h2>3. 评测边界</h2><div class="note"><b>本轮结论：</b>已完成 Argus 最新源码本机多场景运行和 AWAM 独立 sampler 基准；AWAM UI 场景无法通过 Argus 专用布局检查接口，未得到有效的成对结果。WGC 返回 0x80070057 时，FPS、Frame P95、GPU 帧成本应保持缺测。</div><ul id="limitations"></ul><p>AWAM commit：<code>__AWAM_COMMIT__</code> · Argus commit：<code>__ARGUS_COMMIT__</code> · Run：<code>__ARGUS_LABEL__</code> · Argus executable SHA256：<code>__ARGUS_HASH__</code></p><p>Requested client：<code>__CLIENT__</code> · 捕获启用：<code>__CAPTURE__</code> · 捕获 ready：<code>__CAPTURE_READY__</code></p></section>
<section class="card"><h2>4. 运行与公开原始数据</h2><p>先按 Argus 官方《性能测量》指南构建其 window-probe，启动 Argus 测试场景并保存 result.json；再运行脚本：</p><pre><code>scripts/compare-performance.ps1 -ArgusResult &lt;Argus result.json 路径&gt; -ArgusCommit &lt;源码提交 SHA&gt;</code></pre><p>报告会本机执行 <code>Awam.Bench all</code> 并保存原始日志。只会从 Argus 原始 result.json 读取已记录的场景，不会伪造双方共同测量值。</p></section><div class="footer">离线单文件 HTML · 配色：AWAM 青绿、Argus 橙、公开数据蓝。公开数据与本机测量分开呈现。</div></div>
<script type="application/json" id="measurement">__DATA__</script><script>
const d=JSON.parse(document.getElementById('measurement').textContent);const esc=x=>String(x??'—').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
function bars(target,key,max,ticks,unit){let s='';for(const v of ticks){const y=225-v/max*190;s+=`<line class="gline" x1="125" y1="${y}" x2="930" y2="${y}"/><text class="tick" x="115" y="${y+4}" text-anchor="end">${v}</text>`}s+='<line class="axis" x1="125" y1="35" x2="125" y2="225"/><line class="axis" x1="125" y1="225" x2="930" y2="225"/>';const n=d.argusScenes.length;d.argusScenes.forEach((r,i)=>{const v=Number(r[key]||0),w=Math.min(74,600/Math.max(1,n)),gap=(780-n*w)/(n+1),x=125+gap+(w+gap)*i,bh=Math.max(0,v/max*190),y=225-bh;s+=`<rect class="bar-b" x="${x}" y="${y}" width="${w}" height="${bh}"/><text class="val" fill="#f97316" x="${x+w/2}" y="${Math.max(27,y-5)}" text-anchor="middle">${v.toFixed(1)}</text><text class="xlabel" x="${x+w/2}" y="246" text-anchor="middle">${esc(r.name)}</text>`});document.getElementById(target).innerHTML=`<svg class="chart" viewBox="0 0 960 270" role="img" aria-label="Argus 源码场景柱状图">${s}<text class="tick" x="930" y="264" text-anchor="end">${unit}</text></svg>`}
bars('cpuChart','cpuMsPerSecond',Math.max(50,Math.ceil(Math.max(...d.argusScenes.map(x=>x.cpuMsPerSecond),50)/50)*50),[0,50,100,150,200,250].filter(x=>x<=Math.max(250,...d.argusScenes.map(y=>y.cpuMsPerSecond))), 'CPU ms/s');bars('memoryChart','privateMiB',Math.max(200,Math.ceil(Math.max(...d.argusScenes.map(x=>x.privateMiB),200)/50)*50),[0,50,100,150,200].filter(x=>x<=Math.max(200,...d.argusScenes.map(y=>y.privateMiB))), 'MiB');
document.getElementById('scenes').innerHTML='<table><tr><th>场景</th><th>CPU ms/s</th><th>CPU %</th><th>Private MiB</th><th>Working set MiB</th><th>最忙 GPU engine %</th><th>系统忙碌 %</th></tr>'+d.argusScenes.map(r=>`<tr><td>${esc(r.name)}</td><td>${esc(r.cpuMsPerSecond)}</td><td>${esc(r.cpuPercent)}</td><td>${esc(r.privateMiB)}</td><td>${esc(r.workingSetMiB)}</td><td>${esc(r.gpuBusiestEnginePercent)}</td><td>${esc(r.systemBusyPercent)}</td></tr>`).join('')+'</table>';
document.getElementById('limitations').innerHTML=d.limitations.map(x=>`<li>${esc(x)}</li>`).join('');
</script></body></html>
'@

    $html = $html.Replace('__GENERATED__', [System.Net.WebUtility]::HtmlEncode($measurement.generatedAt))
    $html = $html.Replace('__AWAM_MS__', $awamBench.samplerMs.ToString('0.00', [Globalization.CultureInfo]::InvariantCulture))
    $html = $html.Replace('__AWAM_PROCS__', $awamBench.processCount.ToString([Globalization.CultureInfo]::InvariantCulture))
    $html = $html.Replace('__AWAM_BYTES__', $awamBench.allocatedBytes.ToString([Globalization.CultureInfo]::InvariantCulture))
    $html = $html.Replace('__PDH_MS__', $awamBench.pdhMs.ToString('0.00', [Globalization.CultureInfo]::InvariantCulture))
    $html = $html.Replace('__PDH_BYTES__', $awamBench.pdhAllocatedBytes.ToString([Globalization.CultureInfo]::InvariantCulture))
    $html = $html.Replace('__ARGUS_COUNT__', $argusScenes.Count.ToString([Globalization.CultureInfo]::InvariantCulture) + ' 场景')
    foreach ($key in @('LIST_NS', 'APPS_NS', 'APPEND_NS', 'SHORT_NS', 'LONG_MS')) {
        $value = switch ($key) {
            'LIST_NS' { $awamBench.processViewListNs }
            'APPS_NS' { $awamBench.processViewAppsNs }
            'APPEND_NS' { $awamBench.historyAppendNs }
            'SHORT_NS' { $awamBench.historyShortNs }
            'LONG_MS' { $awamBench.historyLongMs }
        }
        $html = $html.Replace("__$key`__", [string]$value)
    }
    $html = $html.Replace('__AWAM_COMMIT__', [System.Net.WebUtility]::HtmlEncode($measurement.awamCommit))
    $html = $html.Replace('__ARGUS_COMMIT__', [System.Net.WebUtility]::HtmlEncode($ArgusCommit))
    $html = $html.Replace('__ARGUS_LABEL__', [System.Net.WebUtility]::HtmlEncode($measurement.argusRunLabel))
    $html = $html.Replace('__ARGUS_HASH__', [System.Net.WebUtility]::HtmlEncode($argus.sha256))
    $html = $html.Replace('__CLIENT__', [System.Net.WebUtility]::HtmlEncode(($argus.requestedClient | ConvertTo-Json -Compress)))
    $html = $html.Replace('__CAPTURE__', [string]$measurement.captureEnabled).Replace('__CAPTURE_READY__', [string]$measurement.captureReady)
    $html = $html.Replace('__DATA__', $dataJson)

    $fullOutput = Join-Path $repo $OutputPath
    New-Item -ItemType Directory -Force (Split-Path -Parent $fullOutput) | Out-Null
    [IO.File]::WriteAllText($fullOutput, $html, [Text.UTF8Encoding]::new($false))
    Write-Host "Report written: $fullOutput"
    Write-Host "AWAM bench log: $benchFullPath"
    Write-Host 'Status: AWAM sampler and Argus UI scenes are separate evidence; no cross-product winner is inferred.'
}
finally {
    Pop-Location
}
