namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV022ShortcutStrings()
    {
        void Seven(string zh, string en, string ko, string zhTw, string ja, string de, string es)
        {
            Add(zh, en, ko);
            AddTranslated(AppLanguage.TraditionalChinese, zh, zhTw);
            AddTranslated(AppLanguage.Japanese, zh, ja);
            AddTranslated(AppLanguage.German, zh, de);
            AddTranslated(AppLanguage.Spanish, zh, es);
        }

        Seven("{0} (PID {1}) 是受保护的系统或当前进程，不能暂停。",
            "{0} (PID {1}) is a protected system or current process and cannot be suspended.",
            "{0}(PID {1})은(는) 보호된 시스템 또는 현재 프로세스이므로 일시 중지할 수 없습니다.",
            "{0} (PID {1}) 是受保護的系統或目前進程，無法暫停。",
            "{0} (PID {1}) は保護されたシステムまたは現在のプロセスであるため、一時停止できません。",
            "{0} (PID {1}) ist ein geschütztes System- oder aktueller Prozess und kann nicht angehalten werden.",
            "{0} (PID {1}) es un sistema protegido o el proceso actual y no se puede suspender.");

        Seven("{0} (PID {1}) 是受保护的系统或当前进程，不能恢复。",
            "{0} (PID {1}) is a protected system or current process and cannot be resumed.",
            "{0}(PID {1})은(는) 보호된 시스템 또는 현재 프로세스이므로 다시 시작할 수 없습니다.",
            "{0} (PID {1}) 是受保護的系統或目前進程，無法恢復。",
            "{0} (PID {1}) は保護されたシステムまたは現在のプロセスであるため、再開できません。",
            "{0} (PID {1}) ist ein geschütztes System- oder aktueller Prozess und kann nicht fortgesetzt werden.",
            "{0} (PID {1}) es un sistema protegido o el proceso actual y no se puede reanudar.");

        Seven("已暂停 {0} (PID {1})。",
            "Suspended {0} (PID {1}).",
            "{0}(PID {1})을(를) 일시 중지했습니다.",
            "已暫停 {0} (PID {1})。",
            "{0} (PID {1}) を一時停止しました。",
            "{0} (PID {1}) wurde angehalten.",
            "Se suspendió {0} (PID {1}).");

        Seven("已恢复 {0} (PID {1})。",
            "Resumed {0} (PID {1}).",
            "{0}(PID {1})을(를) 다시 시작했습니다.",
            "已恢復 {0} (PID {1})。",
            "{0} (PID {1}) を再開しました。",
            "{0} (PID {1}) wurde fortgesetzt.",
            "Se reanudó {0} (PID {1}).");

        Seven("{0} (PID {1}) 暂停失败：{2}",
            "Failed to suspend {0} (PID {1}): {2}",
            "{0}(PID {1}) 일시 중지 실패: {2}",
            "{0} (PID {1}) 暫停失敗：{2}",
            "{0} (PID {1}) の一時停止に失敗しました：{2}",
            "{0} (PID {1}) konnte nicht angehalten werden: {2}",
            "No se pudo suspender {0} (PID {1}): {2}");

        Seven("{0} (PID {1}) 恢复失败：{2}",
            "Failed to resume {0} (PID {1}): {2}",
            "{0}(PID {1}) 다시 시작 실패: {2}",
            "{0} (PID {1}) 恢復失敗：{2}",
            "{0} (PID {1}) の再開に失敗しました：{2}",
            "{0} (PID {1}) konnte nicht fortgesetzt werden: {2}",
            "No se pudo reanudar {0} (PID {1}): {2}");

        Seven("已对 {0} (PID {1}) 执行窗口操作：{2}。",
            "Performed window action on {0} (PID {1}): {2}.",
            "{0}(PID {1})에 창 작업을 수행했습니다: {2}.",
            "已對 {0} (PID {1}) 執行視窗操作：{2}。",
            "{0} (PID {1}) にウィンドウ操作を実行しました：{2}。",
            "Fensteraktion für {0} (PID {1}) ausgeführt: {2}.",
            "Se realizó la acción de ventana en {0} (PID {1}): {2}.");

        Seven("置于前台",
            "Bring to front",
            "맨 앞으로 가져오기",
            "置於前景",
            "前面に表示",
            "In den Vordergrund",
            "Traer al frente");

        Seven("还原窗口",
            "Restore window",
            "창 복원",
            "還原視窗",
            "ウィンドウを元に戻す",
            "Fenster wiederherstellen",
            "Restaurar ventana");

        Seven("最小化窗口",
            "Minimize window",
            "창 최소화",
            "最小化視窗",
            "ウィンドウを最小化",
            "Fenster minimieren",
            "Minimizar ventana");

        Seven("最大化窗口",
            "Maximize window",
            "창 최대화",
            "最大化視窗",
            "ウィンドウを最大化",
            "Fenster maximieren",
            "Maximizar ventana");

        Seven("关闭窗口",
            "Close window",
            "창 닫기",
            "關閉視窗",
            "ウィンドウを閉じる",
            "Fenster schließen",
            "Cerrar ventana");

        Seven("{0} (PID {1}) 窗口操作失败：{2}",
            "Window action failed for {0} (PID {1}): {2}",
            "{0}(PID {1}) 창 작업 실패: {2}",
            "{0} (PID {1}) 視窗操作失敗：{2}",
            "{0} (PID {1}) のウィンドウ操作に失敗しました：{2}",
            "Fensteraktion für {0} (PID {1}) fehlgeschlagen: {2}",
            "Error en la acción de ventana de {0} (PID {1}): {2}");

        Seven("当前系统不支持定位前台窗口。",
            "Locating the foreground window is not supported on this system.",
            "현재 시스템은 포그라운드 창 위치 찾기를 지원하지 않습니다.",
            "目前系統不支援定位前景視窗。",
            "このシステムはフォアグラウンド ウィンドウの特定をサポートしていません。",
            "Das Ermitteln des Vordergrundfensters wird von diesem System nicht unterstützt.",
            "Este sistema no admite localizar la ventana en primer plano.");

        Seven("定位前台窗口",
            "Locate foreground window",
            "포그라운드 창 찾기",
            "定位前景視窗",
            "フォアグラウンド ウィンドウを特定",
            "Vordergrundfenster ermitteln",
            "Localizar ventana en primer plano");

        Seven("未找到可定位的前台窗口。",
            "No foreground window was found to locate.",
            "찾을 수 있는 포그라운드 창이 없습니다.",
            "找不到可定位的前景視窗。",
            "特定できるフォアグラウンド ウィンドウが見つかりませんでした。",
            "Kein Vordergrundfenster zum Ermitteln gefunden.",
            "No se encontró ninguna ventana en primer plano para localizar.");

        Seven("已定位前台窗口：{0} (PID {1})。",
            "Located foreground window: {0} (PID {1}).",
            "포그라운드 창을 찾았습니다: {0} (PID {1}).",
            "已定位前景視窗：{0} (PID {1})。",
            "フォアグラウンド ウィンドウを特定しました：{0} (PID {1})。",
            "Vordergrundfenster ermittelt: {0} (PID {1}).",
            "Ventana en primer plano localizada: {0} (PID {1}).");

        Seven("已定位前台窗口「{0}」(PID {1})。",
            "Located foreground window '{0}' (PID {1}).",
            "포그라운드 창 '{0}'(PID {1})을(를) 찾았습니다.",
            "已定位前景視窗「{0}」(PID {1})。",
            "フォアグラウンド ウィンドウ「{0}」(PID {1}) を特定しました。",
            "Vordergrundfenster „{0}“ (PID {1}) ermittelt.",
            "Ventana en primer plano «{0}» (PID {1}) localizada.");

        Seven("已定位前台窗口进程 (PID {0})。",
            "Located foreground window process (PID {0}).",
            "포그라운드 창 프로세스(PID {0})를 찾았습니다.",
            "已定位前景視窗進程 (PID {0})。",
            "フォアグラウンド ウィンドウのプロセス (PID {0}) を特定しました。",
            "Vordergrundfenster-Prozess (PID {0}) ermittelt.",
            "Proceso de la ventana en primer plano (PID {0}) localizado.");

        Seven("暂停进程",
            "Suspend process",
            "프로세스 일시 중지",
            "暫停進程",
            "プロセスを一時停止",
            "Prozess anhalten",
            "Suspender proceso");

        Seven("暂停进程（当前系统不支持）",
            "Suspend process (unsupported on this system)",
            "프로세스 일시 중지(현재 시스템에서 지원되지 않음)",
            "暫停進程（目前系統不支援）",
            "プロセスを一時停止（このシステムでは未対応）",
            "Prozess anhalten (von diesem System nicht unterstützt)",
            "Suspender proceso (no compatible con este sistema)");

        Seven("恢复进程",
            "Resume process",
            "프로세스 다시 시작",
            "恢復進程",
            "プロセスを再開",
            "Prozess fortsetzen",
            "Reanudar proceso");

        Seven("恢复进程（当前系统不支持）",
            "Resume process (unsupported on this system)",
            "프로세스 다시 시작(현재 시스템에서 지원되지 않음)",
            "恢復進程（目前系統不支援）",
            "プロセスを再開（このシステムでは未対応）",
            "Prozess fortsetzen (von diesem System nicht unterstützt)",
            "Reanudar proceso (no compatible con este sistema)");

        Seven("窗口操作",
            "Window actions",
            "창 작업",
            "視窗操作",
            "ウィンドウ操作",
            "Fensteraktionen",
            "Acciones de ventana");

        Seven("快捷键帮助",
            "Keyboard shortcuts",
            "키보드 단축키",
            "鍵盤快速鍵",
            "キーボード ショートカット",
            "Tastenkürzel",
            "Atajos de teclado");

        Seven("关闭快捷键帮助",
            "Close keyboard shortcuts",
            "키보드 단축키 닫기",
            "關閉鍵盤快速鍵",
            "キーボード ショートカットを閉じる",
            "Tastenkürzel schließen",
            "Cerrar atajos de teclado");

        Seven("窗口内快捷键",
            "In-window shortcuts",
            "창 내부 단축키",
            "視窗內快速鍵",
            "ウィンドウ内ショートカット",
            "Tastenkürzel im Fenster",
            "Atajos dentro de la ventana");

        Seven("切换页面（1–9 对应导航栏顺序）",
            "Switch page (1–9 follow the navigation bar order)",
            "페이지 전환(1–9는 탐색 모음 순서)",
            "切換頁面（1–9 對應導覽列順序）",
            "ページを切り替え（1～9 はナビゲーション バーの順序）",
            "Seite wechseln (1–9 entsprechen der Reihenfolge der Navigationsleiste)",
            "Cambiar de página (1–9 siguen el orden de la barra de navegación)");

        Seven("切换到下一个页面",
            "Switch to the next page",
            "다음 페이지로 전환",
            "切換到下一個頁面",
            "次のページに切り替え",
            "Zur nächsten Seite wechseln",
            "Cambiar a la página siguiente");

        Seven("切换到上一个页面",
            "Switch to the previous page",
            "이전 페이지로 전환",
            "切換到上一個頁面",
            "前のページに切り替え",
            "Zur vorherigen Seite wechseln",
            "Cambiar a la página anterior");

        Seven("聚焦顶部搜索框",
            "Focus the top search box",
            "상단 검색 상자에 포커스",
            "聚焦頂部搜尋框",
            "上部の検索ボックスにフォーカス",
            "Suchfeld oben fokussieren",
            "Enfocar el cuadro de búsqueda superior");

        Seven("暂停或继续采样",
            "Pause or resume sampling",
            "샘플링 일시 중지 또는 다시 시작",
            "暫停或繼續取樣",
            "サンプリングを一時停止または再開",
            "Abtastung anhalten oder fortsetzen",
            "Pausar o reanudar el muestreo");

        Seven("切换浅色 / 深色主题",
            "Toggle light / dark theme",
            "라이트 / 다크 테마 전환",
            "切換淺色 / 深色主題",
            "ライト / ダーク テーマを切り替え",
            "Helles / dunkles Design umschalten",
            "Cambiar entre tema claro y oscuro");

        Seven("立即刷新采样",
            "Refresh sampling now",
            "지금 샘플링 새로 고침",
            "立即重新整理取樣",
            "サンプリングをすぐに更新",
            "Abtastung sofort aktualisieren",
            "Actualizar el muestreo ahora");

        Seven("全选当前进程页或我的关注页中可见的进程",
            "Select all visible processes on the Processes or Favorites page",
            "프로세스 또는 내 즐겨찾기 페이지에서 보이는 모든 프로세스 선택",
            "全選目前進程頁或我的關注頁中可見的進程",
            "プロセス ページまたはお気に入りページで表示中のすべてのプロセスを選択",
            "Alle sichtbaren Prozesse auf der Prozess- oder Favoriten-Seite auswählen",
            "Seleccionar todos los procesos visibles en la página de procesos o favoritos");

        Seven("结束选中的进程（弹出确认）",
            "End selected processes (asks for confirmation)",
            "선택한 프로세스 종료(확인 창 표시)",
            "結束選取的進程（顯示確認）",
            "選択したプロセスを終了（確認あり）",
            "Ausgewählte Prozesse beenden (mit Bestätigung)",
            "Finalizar los procesos seleccionados (pide confirmación)");

        Seven("结束选中的进程（与 Delete 相同确认流程）",
            "End selected processes (same confirmation flow as Delete)",
            "선택한 프로세스 종료(Delete와 동일한 확인 절차)",
            "結束選取的進程（與 Delete 相同確認流程）",
            "選択したプロセスを終了（Delete と同じ確認フロー）",
            "Ausgewählte Prozesse beenden (gleicher Bestätigungsablauf wie Delete)",
            "Finalizar los procesos seleccionados (mismo flujo de confirmación que Delete)");

        Seven("打开或关闭快捷键帮助",
            "Open or close keyboard shortcuts help",
            "키보드 단축키 도움말 열기 또는 닫기",
            "開啟或關閉快速鍵說明",
            "キーボード ショートカット ヘルプを開く/閉じる",
            "Tastenkürzel-Hilfe öffnen oder schließen",
            "Abrir o cerrar la ayuda de atajos de teclado");

        Seven("关闭帮助 / 菜单 / 确认框，或清除多选",
            "Close help / menu / confirmation, or clear multi-selection",
            "도움말 / 메뉴 / 확인 창 닫기 또는 다중 선택 해제",
            "關閉說明 / 選單 / 確認框，或清除多選",
            "ヘルプ / メニュー / 確認ダイアログを閉じる、または複数選択を解除",
            "Hilfe / Menü / Bestätigungsdialog schließen oder Mehrfachauswahl aufheben",
            "Cerrar ayuda / menú / confirmación o borrar la selección múltiple");

        Seven("Windows 全局热键（可在设置中自定义）",
            "Windows global hotkeys (customizable in Settings)",
            "Windows 전역 단축키(설정에서 사용자 지정 가능)",
            "Windows 全域快速鍵（可在設定中自訂）",
            "Windows グローバル ホットキー（設定でカスタマイズ可能）",
            "Windows-globale Tastenkürzel (in den Einstellungen anpassbar)",
            "Atajos globales de Windows (personalizables en Configuración)");

        Seven("（未启用）",
            " (disabled)",
            " (비활성화됨)",
            "（未啟用）",
            "（無効）",
            " (deaktiviert)",
            " (desactivado)");

        Seven("显示或隐藏主窗口",
            "Show or hide the main window",
            "기본 창 표시 또는 숨기기",
            "顯示或隱藏主視窗",
            "メイン ウィンドウを表示/非表示",
            "Hauptfenster anzeigen oder ausblenden",
            "Mostrar u ocultar la ventana principal");

        Seven("连续按两次快速呼出主窗口",
            "Press twice in a row to quickly open the main window",
            "연속으로 두 번 눌러 기본 창 빠르게 열기",
            "連續按兩次快速呼出主視窗",
            "2 回続けて押してメイン ウィンドウをすばやく表示",
            "Zweimal hintereinander drücken, um das Hauptfenster schnell zu öffnen",
            "Pulsar dos veces seguidas para abrir rápidamente la ventana principal");

        Seven("全局热键由系统注册，可在设置中启用、停用或修改；格式无效或已被占用时会自动回滚并提示。",
            "Global hotkeys are registered with the system and can be enabled, disabled or changed in Settings; invalid or already-used combinations are rolled back with a notice.",
            "전역 단축키는 시스템에 등록되며 설정에서 활성화, 비활성화 또는 변경할 수 있습니다. 형식이 잘못되었거나 이미 사용 중인 조합은 자동으로 되돌리고 알립니다.",
            "全域快速鍵由系統註冊，可在設定中啟用、停用或修改；格式無效或已被占用時會自動回復並提示。",
            "グローバル ホットキーはシステムに登録され、設定で有効化、無効化、変更できます。無効な形式や使用済みの組み合わせは自動的に元に戻して通知します。",
            "Globale Tastenkürzel werden beim System registriert und können in den Einstellungen aktiviert, deaktiviert oder geändert werden; ungültige oder bereits belegte Kombinationen werden zurückgesetzt und gemeldet.",
            "Los atajos globales se registran en el sistema y se pueden activar, desactivar o cambiar en Configuración; las combinaciones no válidas o ya ocupadas se revierten con un aviso.");

        Seven("按 F1 或 Esc 关闭；点击空白处也可关闭。",
            "Press F1 or Esc to close; clicking the backdrop also closes it.",
            "F1 또는 Esc로 닫을 수 있으며 바깥 영역을 클릭해도 닫힙니다.",
            "按 F1 或 Esc 關閉；點擊空白處也可關閉。",
            "F1 または Esc で閉じます。背景をクリックしても閉じます。",
            "Mit F1 oder Esc schließen; ein Klick auf den Hintergrund schließt ebenfalls.",
            "Pulse F1 o Esc para cerrar; hacer clic en el fondo también lo cierra.");

        Seven("欢迎使用 Awam",
            "Welcome to Awam",
            "Awam에 오신 것을 환영합니다",
            "歡迎使用 Awam",
            "Awam へようこそ",
            "Willkommen bei Awam",
            "Bienvenido a Awam");

        Seven("轻量、原生、注重隐私的 Windows 任务管理器。",
            "A lightweight, native, privacy-first Windows task manager.",
            "가볍고 네이티브이며 개인 정보를 중시하는 Windows 작업 관리자입니다.",
            "輕量、原生、注重隱私的 Windows 工作管理員。",
            "軽量でネイティブ、プライバシー重視の Windows タスク マネージャー。",
            "Ein schlanker, nativer Windows-Task-Manager mit Fokus auf Datenschutz.",
            "Un administrador de tareas de Windows ligero, nativo y centrado en la privacidad.");

        Seven("轻量原生",
            "Lightweight & native",
            "가볍고 네이티브",
            "輕量原生",
            "軽量でネイティブ",
            "Schlank & nativ",
            "Ligero y nativo");

        Seven("原生采样与渲染，启动快、占用低；默认浅色主题。",
            "Native sampling and rendering start fast with low overhead; light theme by default.",
            "네이티브 샘플링과 렌더링으로 빠르게 시작하고 오버헤드가 낮으며 기본 테마는 라이트입니다.",
            "原生取樣與渲染，啟動快、佔用低；預設淺色主題。",
            "ネイティブなサンプリングとレンダリングで起動が速く低負荷。既定はライト テーマです。",
            "Native Abtastung und Darstellung starten schnell mit geringem Aufwand; standardmäßig helles Design.",
            "El muestreo y la representación nativos arrancan rápido con poco consumo; tema claro por defecto.");

        Seven("隐私优先",
            "Privacy first",
            "개인 정보 우선",
            "隱私優先",
            "プライバシー優先",
            "Datenschutz zuerst",
            "Privacidad primero");

        Seven("无遥测、无账号、无云端依赖，数据只留在本机。",
            "No telemetry, no account, no cloud dependency; data stays on this device.",
            "원격 측정, 계정, 클라우드 의존성이 없으며 데이터는 이 장치에만 남습니다.",
            "無遙測、無帳號、無雲端依賴，資料只留在本機。",
            "テレメトリ、アカウント、クラウド依存はなく、データはこのデバイスにのみ残ります。",
            "Keine Telemetrie, kein Konto, keine Cloud-Abhängigkeit; Daten bleiben auf diesem Gerät.",
            "Sin telemetría, sin cuenta y sin dependencia de la nube; los datos permanecen en este dispositivo.");

        Seven("合并 Restart Manager 与句柄扫描，快速找出锁定文件的进程。",
            "Combines Restart Manager and handle scanning to quickly find processes locking a file.",
            "Restart Manager와 핸들 검사를 결합하여 파일을 잠근 프로세스를 빠르게 찾습니다.",
            "合併 Restart Manager 與控制代碼掃描，快速找出鎖定檔案的進程。",
            "Restart Manager とハンドル スキャンを組み合わせ、ファイルをロックしているプロセスをすばやく特定します。",
            "Kombiniert Restart Manager und Handle-Scan, um Prozesse schnell zu finden, die eine Datei sperren.",
            "Combina Restart Manager y el análisis de identificadores para encontrar rápido los procesos que bloquean un archivo.");

        Seven("本机 MCP",
            "Local MCP",
            "로컬 MCP",
            "本機 MCP",
            "ローカル MCP",
            "Lokales MCP",
            "MCP local");

        Seven("使用 --mcp 可选开启只读 stdio 服务，方便 AI 工具排查。",
            "Optionally start a read-only stdio server with --mcp for AI tool diagnostics.",
            "--mcp로 선택적으로 읽기 전용 stdio 서버를 시작하여 AI 도구 진단을 돕습니다.",
            "使用 --mcp 可選開啟唯讀 stdio 服務，方便 AI 工具排查。",
            "--mcp で必要に応じて読み取り専用の stdio サーバーを起動でき、AI ツールでの調査に便利です。",
            "Mit --mcp optional einen schreibgeschützten stdio-Server für die Fehlersuche mit KI-Werkzeugen starten.",
            "Inicie opcionalmente un servidor stdio de solo lectura con --mcp para diagnóstico con herramientas de IA.");

        Seven("快捷键",
            "Keyboard shortcuts",
            "키보드 단축키",
            "快速鍵",
            "ショートカット",
            "Tastenkürzel",
            "Atajos de teclado");

        Seven("按 F1 随时查看全部快捷键与可自定义的全局热键。",
            "Press F1 anytime to view all shortcuts and customizable global hotkeys.",
            "언제든 F1을 눌러 모든 단축키와 사용자 지정 가능한 전역 단축키를 확인하세요.",
            "按 F1 隨時查看全部快速鍵與可自訂的全域快速鍵。",
            "F1 を押すといつでもすべてのショートカットとカスタマイズ可能なグローバル ホットキーを確認できます。",
            "Mit F1 jederzeit alle Tastenkürzel und anpassbare globale Tastenkürzel anzeigen.",
            "Pulse F1 en cualquier momento para ver todos los atajos y los atajos globales personalizables.");

        Seven("按 Esc 可跳过",
            "Press Esc to skip",
            "Esc를 눌러 건너뛰기",
            "按 Esc 可略過",
            "Esc でスキップ",
            "Mit Esc überspringen",
            "Pulse Esc para omitir");

        Seven("跳过",
            "Skip",
            "건너뛰기",
            "略過",
            "スキップ",
            "Überspringen",
            "Omitir");

        Seven("开始使用",
            "Get started",
            "시작하기",
            "開始使用",
            "はじめる",
            "Loslegen",
            "Empezar");
    }
}
