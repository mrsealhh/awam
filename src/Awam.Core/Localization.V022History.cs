namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV022HistoryStrings()
    {
        void Seven(string zh, string en, string ko, string zhTw, string ja, string de, string es)
        {
            Add(zh, en, ko);
            AddTranslated(AppLanguage.TraditionalChinese, zh, zhTw);
            AddTranslated(AppLanguage.Japanese, zh, ja);
            AddTranslated(AppLanguage.German, zh, de);
            AddTranslated(AppLanguage.Spanish, zh, es);
        }

        Seven("高负载事件",
            "High-load events",
            "고부하 이벤트",
            "高負載事件",
            "高負荷イベント",
            "Lastspitzen-Ereignisse",
            "Eventos de carga alta");

        Seven("阈值：CPU {0}% · 内存 {1}% · GPU {2}% · 磁盘 {3} MB/s · 网络 {4} MB/s",
            "Thresholds: CPU {0}% · Memory {1}% · GPU {2}% · Disk {3} MB/s · Network {4} MB/s",
            "임계값: CPU {0}% · 메모리 {1}% · GPU {2}% · 디스크 {3} MB/s · 네트워크 {4} MB/s",
            "閾值：CPU {0}% · 記憶體 {1}% · GPU {2}% · 磁碟 {3} MB/s · 網路 {4} MB/s",
            "しきい値: CPU {0}% · メモリ {1}% · GPU {2}% · ディスク {3} MB/s · ネットワーク {4} MB/s",
            "Schwellenwerte: CPU {0} % · Arbeitsspeicher {1} % · GPU {2} % · Datenträger {3} MB/s · Netzwerk {4} MB/s",
            "Umbrales: CPU {0}% · Memoria {1}% · GPU {2}% · Disco {3} MB/s · Red {4} MB/s");

        Seven("点击事件可跳转到峰值时刻",
            "Click an event to jump to its peak",
            "이벤트를 클릭하면 최고 시점으로 이동합니다",
            "點擊事件可跳轉至尖峰時刻",
            "イベントをクリックするとピーク時刻へ移動します",
            "Klicken Sie auf ein Ereignis, um zur Spitze zu springen",
            "Haz clic en un evento para saltar a su pico");

        Seven("所选范围未检测到明显高负载时段",
            "No obvious high-load period detected in the selected range",
            "선택한 범위에서 뚜렷한 고부하 구간이 감지되지 않았습니다",
            "所選範圍未偵測到明顯高負載時段",
            "選択範囲に明らかな高負荷期間は検出されませんでした",
            "Im ausgewählten Bereich wurden keine deutlichen Hochlastphasen erkannt",
            "No se detectó ningún periodo evidente de carga alta en el rango seleccionado");

        Seven("CPU 高峰",
            "CPU peak",
            "CPU 피크",
            "CPU 尖峰",
            "CPU ピーク",
            "CPU-Spitze",
            "Pico de CPU");

        Seven("内存高峰",
            "Memory peak",
            "메모리 피크",
            "記憶體尖峰",
            "メモリ ピーク",
            "Arbeitsspeicher-Spitze",
            "Pico de memoria");

        Seven("磁盘高峰",
            "Disk peak",
            "디스크 피크",
            "磁碟尖峰",
            "ディスク ピーク",
            "Datenträger-Spitze",
            "Pico de disco");

        Seven("网络高峰",
            "Network peak",
            "네트워크 피크",
            "網路尖峰",
            "ネットワーク ピーク",
            "Netzwerk-Spitze",
            "Pico de red");

        Seven("GPU 高峰",
            "GPU peak",
            "GPU 피크",
            "GPU 尖峰",
            "GPU ピーク",
            "GPU-Spitze",
            "Pico de GPU");

        Seven("{0} · {1}–{2} · 峰值 {3}",
            "{0} · {1}–{2} · peak {3}",
            "{0} · {1}–{2} · 최고 {3}",
            "{0} · {1}–{2} · 尖峰 {3}",
            "{0} · {1}–{2} · ピーク {3}",
            "{0} · {1}–{2} · Spitze {3}",
            "{0} · {1}–{2} · pico {3}");

        Seven("持续 {0} · {1} 个样本 · 阈值 {2}",
            "Lasted {0} · {1} samples · threshold {2}",
            "지속 {0} · {1}개 샘플 · 임계값 {2}",
            "持續 {0} · {1} 個樣本 · 閾值 {2}",
            "継続 {0} · {1} サンプル · しきい値 {2}",
            "Dauer {0} · {1} Proben · Schwellenwert {2}",
            "Duración {0} · {1} muestras · umbral {2}");

        Seven("时段 Top 进程",
            "Top processes in range",
            "구간별 상위 프로세스",
            "時段 Top 行程",
            "期間内の上位プロセス",
            "Top-Prozesse im Zeitraum",
            "Procesos principales del rango");

        Seven("所选时间范围内按采样点 Top 5 快照聚合（仅覆盖最近约 4.8 小时内存快照）",
            "Aggregated from per-sample Top 5 snapshots within the selected range (only recent ~4.8 h in-memory snapshots are covered)",
            "선택한 시간 범위의 샘플별 Top 5 스냅샷을 집계합니다(최근 약 4.8시간 메모리 스냅샷만 포함)",
            "所選時間範圍內按取樣點 Top 5 快照彙總（僅涵蓋最近約 4.8 小時記憶體快照）",
            "選択した時間範囲内のサンプルごとの Top 5 スナップショットから集計（直近約 4.8 時間のメモリ内スナップショットのみ対象）",
            "Aggregiert aus den Top-5-Momentaufnahmen pro Probe im ausgewählten Bereich (nur die letzten ca. 4,8 h im Arbeitsspeicher)",
            "Agregado a partir de las instantáneas Top 5 por muestra dentro del rango seleccionado (solo cubre las instantáneas en memoria de las últimas ~4,8 h)");

        Seven("该时段没有 Top 进程快照",
            "No Top process snapshots in this range",
            "이 구간에 Top 프로세스 스냅샷이 없습니다",
            "此時段沒有 Top 行程快照",
            "この期間に Top プロセスのスナップショットはありません",
            "Keine Top-Prozess-Momentaufnahmen in diesem Zeitraum",
            "No hay instantáneas de procesos principales en este rango");

        Seven("仅使用内存中保留的最近约 4.8 小时 Top 5 快照，不伪造更早的逐进程历史。",
            "Only the recent ~4.8 h of Top 5 snapshots kept in memory are used; earlier per-process history is not fabricated.",
            "메모리에 보관된 최근 약 4.8시간의 Top 5 스냅샷만 사용하며 더 이전의 프로세스별 기록을 꾸며내지 않습니다.",
            "僅使用記憶體中保留的最近約 4.8 小時 Top 5 快照，不偽造更早的逐行程歷史。",
            "メモリに保持された直近約 4.8 時間の Top 5 スナップショットのみを使用し、それ以前のプロセス別履歴は捏造しません。",
            "Es werden nur die letzten ca. 4,8 h der im Arbeitsspeicher gehaltenen Top-5-Momentaufnahmen verwendet; ältere prozessbezogene Verläufe werden nicht erfunden.",
            "Solo se usan las instantáneas Top 5 de las últimas ~4,8 h conservadas en memoria; no se inventa historial por proceso anterior.");

        Seven("按平均 CPU 排序 · 所选时间范围内聚合",
            "Sorted by average CPU · aggregated over the selected range",
            "평균 CPU 순 정렬 · 선택한 시간 범위 집계",
            "依平均 CPU 排序 · 所選時間範圍內彙總",
            "平均 CPU 順 · 選択した時間範囲で集計",
            "Nach durchschnittlicher CPU sortiert · über den ausgewählten Zeitraum aggregiert",
            "Ordenado por CPU media · agregado en el rango seleccionado");

        Seven("PID {0} · 样本 {1} · 峰值内存 {2:0.0}%",
            "PID {0} · {1} samples · peak memory {2:0.0}%",
            "PID {0} · 샘플 {1} · 최고 메모리 {2:0.0}%",
            "PID {0} · 樣本 {1} · 尖峰記憶體 {2:0.0}%",
            "PID {0} · サンプル {1} · ピーク メモリ {2:0.0}%",
            "PID {0} · {1} Proben · Speicherspitze {2:0.0} %",
            "PID {0} · {1} muestras · pico de memoria {2:0.0}%");

        Seven("均 CPU {0}",
            "Avg CPU {0}",
            "평균 CPU {0}",
            "均 CPU {0}",
            "平均 CPU {0}",
            "Ø CPU {0}",
            "CPU media {0}");
    }
}
