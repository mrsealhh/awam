namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV021MainStrings()
    {
        void Seven(string zh, string en, string ko, string zhTw, string ja, string de, string es)
        {
            Add(zh, en, ko);
            AddTranslated(AppLanguage.TraditionalChinese, zh, zhTw);
            AddTranslated(AppLanguage.Japanese, zh, ja);
            AddTranslated(AppLanguage.German, zh, de);
            AddTranslated(AppLanguage.Spanish, zh, es);
        }

        Seven("保存设置失败：{0}",
            "Failed to save settings: {0}",
            "설정 저장 실패: {0}",
            "儲存設定失敗：{0}",
            "設定の保存に失敗しました：{0}",
            "Einstellungen konnten nicht gespeichert werden: {0}",
            "No se pudo guardar la configuración: {0}");

        Seven("• 本机只读 MCP：显式传入 `--mcp` 时在 stdio 上提供单行 JSON-RPC 服务（默认不启动、不监听端口、无修改工具），共 13 个只读工具：`list_processes`、`get_process`、`system_summary`、`get_hardware`、`list_services`、`list_startup`、`list_connections`、`find_file_holders`，以及历史 `list_history_metrics`、`get_history_series`、`find_history_events`、`get_history_moment`、`get_history_processes`；默认对路径、账户、命令行参数与远端地址脱敏，显式传 `includeSensitive: true` 才返回原始值；文件占用合并 Restart Manager 与用户态句柄扫描（共享打开与目录句柄）。",
            "• Local read-only MCP: passing `--mcp` explicitly serves newline-delimited JSON-RPC on stdio (off by default, no listening port, no mutating tools) with 13 read-only tools: `list_processes`, `get_process`, `system_summary`, `get_hardware`, `list_services`, `list_startup`, `list_connections`, `find_file_holders`, plus history tools `list_history_metrics`, `get_history_series`, `find_history_events`, `get_history_moment` and `get_history_processes`; paths, accounts, command arguments and remote addresses are redacted by default and only returned raw with explicit `includeSensitive: true`; file holders combine Restart Manager and user-mode handle scanning (shared opens and directory handles).",
            "• 로컬 읽기 전용 MCP: `--mcp`를 명시적으로 전달하면 stdio에서 줄 단위 JSON-RPC 서비스를 제공합니다(기본 꺼짐, 수신 포트 없음, 수정 도구 없음). 총 13개 읽기 전용 도구: `list_processes`, `get_process`, `system_summary`, `get_hardware`, `list_services`, `list_startup`, `list_connections`, `find_file_holders`, 그리고 기록 도구 `list_history_metrics`, `get_history_series`, `find_history_events`, `get_history_moment`, `get_history_processes`. 경로·계정·명령줄 인수·원격 주소는 기본적으로 마스킹되며 `includeSensitive: true`를 명시해야 원본을 반환합니다. 파일 점유는 Restart Manager와 사용자 모드 핸들 검색(공유 열기·디렉터리 핸들)을 결합합니다.",
            "• 本機唯讀 MCP：明確傳入 `--mcp` 時於 stdio 提供逐行 JSON-RPC 服務（預設不啟動、不監聽連接埠、無修改工具），共 13 個唯讀工具：`list_processes`、`get_process`、`system_summary`、`get_hardware`、`list_services`、`list_startup`、`list_connections`、`find_file_holders`，以及歷史 `list_history_metrics`、`get_history_series`、`find_history_events`、`get_history_moment`、`get_history_processes`；預設對路徑、帳戶、命令列參數與遠端位址脫敏，明確傳入 `includeSensitive: true` 才回傳原始值；檔案佔用合併 Restart Manager 與使用者模式控制代碼掃描（共用開啟與目錄控制代碼）。",
            "• ローカル読み取り専用 MCP：`--mcp` を明示的に指定すると stdio で行単位の JSON-RPC サービスを提供します（既定で無効、待受ポートなし、変更ツールなし）。全 13 個の読み取り専用ツール：`list_processes`、`get_process`、`system_summary`、`get_hardware`、`list_services`、`list_startup`、`list_connections`、`find_file_holders`、履歴ツール `list_history_metrics`、`get_history_series`、`find_history_events`、`get_history_moment`、`get_history_processes`。パス・アカウント・コマンドライン引数・リモートアドレスは既定でマスクされ、`includeSensitive: true` を明示した場合のみ元の値を返します。ファイルの使用中プロセスは Restart Manager とユーザーモードのハンドル走査（共有オープンとディレクトリハンドル）を組み合わせます。",
            "• Lokales schreibgeschütztes MCP: Mit explizitem `--mcp` wird auf stdio ein zeilenbasiertes JSON-RPC-Angebot gestartet (standardmäßig aus, kein Listening-Port, keine ändernden Werkzeuge) mit 13 schreibgeschützten Werkzeugen: `list_processes`, `get_process`, `system_summary`, `get_hardware`, `list_services`, `list_startup`, `list_connections`, `find_file_holders` sowie den Verlaufswerkzeugen `list_history_metrics`, `get_history_series`, `find_history_events`, `get_history_moment` und `get_history_processes`; Pfade, Konten, Befehlszeilenargumente und Remote-Adressen werden standardmäßig maskiert und nur mit explizitem `includeSensitive: true` im Original geliefert; Dateisperren kombinieren Restart Manager mit einer Handle-Suche im Benutzermodus (gemeinsame Öffnungen und Verzeichnis-Handles).",
            "• MCP local de solo lectura: al pasar `--mcp` explícitamente se sirve JSON-RPC por líneas en stdio (desactivado por defecto, sin puerto de escucha ni herramientas de modificación) con 13 herramientas de solo lectura: `list_processes`, `get_process`, `system_summary`, `get_hardware`, `list_services`, `list_startup`, `list_connections`, `find_file_holders`, además de las de historial `list_history_metrics`, `get_history_series`, `find_history_events`, `get_history_moment` y `get_history_processes`; las rutas, cuentas, argumentos de comando y direcciones remotas se enmascaran por defecto y solo se devuelven sin enmascarar con `includeSensitive: true`; los bloqueos de archivos combinan Restart Manager con un escaneo de identificadores en modo usuario (aperturas compartidas e identificadores de directorio).");

        Seven("下载地址暂不可用（HTTP 404）：版本资源可能尚未上传，请稍后重试。",
            "The download URL is currently unavailable (HTTP 404): the release asset may not be uploaded yet. Please try again later.",
            "다운로드 주소를 일시적으로 사용할 수 없습니다(HTTP 404): 버전 리소스가 아직 업로드되지 않았을 수 있으니 잠시 후 다시 시도하세요.",
            "下載位址暫時無法使用（HTTP 404）：版本資源可能尚未上傳，請稍後再試。",
            "ダウンロード URL は現在利用できません（HTTP 404）：リリース資産がまだアップロードされていない可能性があります。しばらくしてから再試行してください。",
            "Die Download-Adresse ist derzeit nicht verfügbar (HTTP 404): Das Release-Asset wurde möglicherweise noch nicht hochgeladen. Bitte später erneut versuchen.",
            "La dirección de descarga no está disponible temporalmente (HTTP 404): es posible que el recurso de la versión aún no se haya subido. Inténtalo de nuevo más tarde.");
    }
}
