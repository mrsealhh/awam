namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV0239MainStrings()
    {
        void Seven(string zh, string en, string ko, string zhTw, string ja, string de, string es)
        {
            Add(zh, en, ko);
            AddTranslated(AppLanguage.TraditionalChinese, zh, zhTw);
            AddTranslated(AppLanguage.Japanese, zh, ja);
            AddTranslated(AppLanguage.German, zh, de);
            AddTranslated(AppLanguage.Spanish, zh, es);
        }

        Seven("返回每个核心",
            "Back to all cores",
            "전체 코어로 돌아가기",
            "返回每個核心",
            "全コアに戻る",
            "Zurück zu allen Kernen",
            "Volver a todos los núcleos");
        Seven("进程页顶部状态",
            "Process page top status",
            "프로세스 페이지 상단 상태",
            "進程頁頂部狀態",
            "プロセス ページ上部の状態",
            "Status oben auf der Prozessseite",
            "Estado superior de la página de procesos");
        Seven("显示进程页顶部状态",
            "Show process page top status",
            "프로세스 페이지 상단 상태 표시",
            "顯示進程頁頂部狀態",
            "プロセス ページ上部の状態を表示",
            "Status oben auf der Prozessseite anzeigen",
            "Mostrar estado superior de la página de procesos");
        Seven("显示进程页顶部的 CPU、内存、磁盘、网络与 GPU 概览状态卡片；关闭后进程表获得更多空间，默认开启。",
            "Show the CPU, memory, disk, network and GPU overview cards at the top of the Processes page; turn off to give the process table more room. Enabled by default.",
            "프로세스 페이지 상단에 CPU, 메모리, 디스크, 네트워크 및 GPU 개요 상태 카드를 표시합니다. 끄면 프로세스 표가 더 많은 공간을 차지합니다. 기본값은 켜짐입니다.",
            "顯示進程頁頂部的 CPU、記憶體、磁碟、網路與 GPU 概覽狀態卡片；關閉後進程表獲得更多空間，預設開啟。",
            "プロセス ページ上部に CPU、メモリ、ディスク、ネットワーク、GPU の概要カードを表示します。オフにするとプロセス一覧に広いスペースを確保できます。既定ではオンです。",
            "Zeigt oben auf der Prozessseite die Übersichtskarten für CPU, Arbeitsspeicher, Datenträger, Netzwerk und GPU an; ausgeschaltet erhält die Prozesstabelle mehr Platz. Standardmäßig aktiviert.",
            "Muestra las tarjetas de resumen de CPU, memoria, disco, red y GPU en la parte superior de la página de procesos; desactívalo para dar más espacio a la tabla de procesos. Activado de forma predeterminada.");
    }
}
