namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV021PluginStrings()
    {
        void Seven(string zh, string en, string ko, string zhTw, string ja, string de, string es)
        {
            Add(zh, en, ko);
            AddTranslated(AppLanguage.TraditionalChinese, zh, zhTw);
            AddTranslated(AppLanguage.Japanese, zh, ja);
            AddTranslated(AppLanguage.German, zh, de);
            AddTranslated(AppLanguage.Spanish, zh, es);
        }

        Seven("隐私提示：启用 AI 分析后，Awam 会将当前性能指标摘要与占用最高的 Top 8 进程名称（含 PID、CPU、内存及可用时的 GPU 占用）发送到你在上方填写的 AI 接口地址；不会发送进程完整路径、命令行、本机文件路径或 API Key（API Key 仅用于请求的 Authorization 头，Windows 下以系统 DPAPI 加密保存在本机 preferences.txt，其他平台仅做兼容编码）。",
            "Privacy notice: with AI analysis enabled, Awam sends a summary of current performance metrics and the names of the top 8 processes by CPU/memory usage (PID, CPU, memory and, when available, GPU usage) to the AI endpoint you enter above; it does not send full process paths, command lines, local file paths or the API key (the API key is used only for the request's Authorization header and is stored locally in preferences.txt encrypted with Windows DPAPI on Windows; other platforms use a compatibility encoding only).",
            "개인 정보 보호 안내: AI 분석을 활성화하면 Awam은 현재 성능 지표 요약과 CPU/메모리 사용량이 가장 높은 상위 8개 프로세스 이름(PID, CPU, 메모리 및 사용 가능한 경우 GPU 사용량 포함)을 위에서 입력한 AI 엔드포인트로 전송합니다. 전체 프로세스 경로, 명령줄, 로컬 파일 경로 또는 API Key는 전송하지 않습니다(API Key는 요청의 Authorization 헤더에만 사용되며 Windows에서는 시스템 DPAPI로 암호화되어 로컬 preferences.txt에 저장되고 다른 플랫폼에서는 호환 인코딩만 적용됩니다).",
            "隱私提示：啟用 AI 分析後，Awam 會將目前效能指標摘要與佔用最高的 Top 8 處理程序名稱（含 PID、CPU、記憶體及可用時的 GPU 佔用）傳送到你在上方填寫的 AI 介面位址；不會傳送處理程序完整路徑、命令列、本機檔案路徑或 API Key（API Key 僅用於請求的 Authorization 標頭，Windows 下以系統 DPAPI 加密儲存在本機 preferences.txt，其他平台僅做相容編碼）。",
            "プライバシーに関する注意：AI 分析を有効にすると、Awam は現在のパフォーマンス指標の要約と CPU/メモリ使用率上位 8 プロセスの名前（PID、CPU、メモリ、利用可能な場合は GPU 使用率を含む）を、上で入力した AI エンドポイントに送信します。プロセスの完全なパス、コマンド ライン、ローカル ファイル パス、API Key は送信しません（API Key はリクエストの Authorization ヘッダーにのみ使用され、Windows ではシステム DPAPI で暗号化してローカルの preferences.txt に保存され、その他のプラットフォームでは互換エンコードのみが行われます）。",
            "Datenschutzhinweis: Mit aktivierter KI-Analyse sendet Awam eine Zusammenfassung der aktuellen Leistungsmetriken und die Namen der 8 Prozesse mit der höchsten CPU-/Speicherauslastung (PID, CPU, Speicher und, falls verfügbar, GPU-Auslastung) an den oben eingegebenen KI-Endpunkt; vollständige Prozesspfade, Befehlszeilen, lokale Dateipfade und der API-Schlüssel werden nicht gesendet (der API-Schlüssel wird nur für den Authorization-Header der Anfrage verwendet und auf Windows mit Windows-DPAPI verschlüsselt lokal in preferences.txt gespeichert; andere Plattformen verwenden nur eine Kompatibilitätskodierung).",
            "Aviso de privacidad: al activar el análisis de IA, Awam envía un resumen de las métricas de rendimiento actuales y los nombres de los 8 procesos con mayor uso de CPU/memoria (PID, CPU, memoria y, si está disponible, uso de GPU) al endpoint de IA que introduzca arriba; no se envían rutas completas de procesos, líneas de comandos, rutas de archivos locales ni la clave API (la clave API solo se usa para el encabezado Authorization de la solicitud y se guarda localmente en preferences.txt cifrada con DPAPI de Windows en Windows; otras plataformas usan solo una codificación de compatibilidad).");
        Seven("兼容 OpenAI Chat Completions 格式（例如 OpenAI / 本地兼容网关）。API Key 在 Windows 下以系统 DPAPI 加密保存在本机 preferences.txt（其他平台仅做兼容编码）；不填写 Key 时不会发送 Authorization 头。非本机地址必须使用 HTTPS，http 仅允许 localhost、127.0.0.1 或 [::1]。",
            "Uses the OpenAI Chat Completions format (for example OpenAI or a local compatible gateway). On Windows the API key is encrypted with system DPAPI and stored locally in preferences.txt (other platforms use a compatibility encoding only); when no key is entered, no Authorization header is sent. Non-local addresses must use HTTPS; plain http is allowed only for localhost, 127.0.0.1 or [::1].",
            "OpenAI Chat Completions 형식(예: OpenAI 또는 로컬 호환 게이트웨이)과 호환됩니다. API Key는 Windows에서 시스템 DPAPI로 암호화되어 로컬 preferences.txt에 저장됩니다(다른 플랫폼은 호환 인코딩만 적용). Key를 입력하지 않으면 Authorization 헤더를 보내지 않습니다. 로컬이 아닌 주소는 HTTPS를 사용해야 하며 http는 localhost, 127.0.0.1 또는 [::1]에서만 허용됩니다.",
            "相容於 OpenAI Chat Completions 格式（例如 OpenAI / 本機相容網關）。API Key 在 Windows 下以系統 DPAPI 加密儲存在本機 preferences.txt（其他平台僅做相容編碼）；不填寫 Key 時不會傳送 Authorization 標頭。非本機位址必須使用 HTTPS，http 僅允許 localhost、127.0.0.1 或 [::1]。",
            "OpenAI Chat Completions 形式（例：OpenAI / ローカル互換ゲートウェイ）と互換性があります。API Key は Windows ではシステム DPAPI で暗号化してローカルの preferences.txt に保存されます（その他のプラットフォームでは互換エンコードのみ）。Key を入力しない場合、Authorization ヘッダーは送信されません。ローカル以外のアドレスには HTTPS が必要で、http は localhost、127.0.0.1、[::1] のみ許可されます。",
            "Kompatibel mit dem OpenAI Chat Completions-Format (z. B. OpenAI oder ein lokales kompatibles Gateway). Der API-Schlüssel wird unter Windows mit System-DPAPI verschlüsselt lokal in preferences.txt gespeichert (andere Plattformen verwenden nur eine Kompatibilitätskodierung); wenn kein Schlüssel eingegeben wird, wird kein Authorization-Header gesendet. Adressen außerhalb des lokalen Rechners müssen HTTPS verwenden; http ist nur für localhost, 127.0.0.1 oder [::1] zulässig.",
            "Compatible con el formato OpenAI Chat Completions (por ejemplo, OpenAI o una pasarela local compatible). En Windows, la clave API se cifra con DPAPI del sistema y se guarda localmente en preferences.txt (otras plataformas usan solo una codificación de compatibilidad); si no se introduce ninguna clave, no se envía el encabezado Authorization. Las direcciones no locales deben usar HTTPS; http solo se permite para localhost, 127.0.0.1 o [::1].");
        Seven("AI 接口地址：非本机地址必须使用 HTTPS。",
            "AI endpoint: non-local addresses must use HTTPS.",
            "AI 엔드포인트: 로컬이 아닌 주소는 HTTPS를 사용해야 합니다.",
            "AI 介面位址：非本機位址必須使用 HTTPS。",
            "AI エンドポイント: ローカル以外のアドレスには HTTPS が必要です。",
            "KI-Endpunkt: Adressen außerhalb des lokalen Rechners müssen HTTPS verwenden.",
            "Endpoint de IA: las direcciones no locales deben usar HTTPS.");
    }
}
