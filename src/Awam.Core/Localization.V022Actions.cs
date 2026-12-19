namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV022ActionStrings()
    {
        void Seven(string zh, string en, string ko, string zhTw, string ja, string de, string es)
        {
            Add(zh, en, ko);
            AddTranslated(AppLanguage.TraditionalChinese, zh, zhTw);
            AddTranslated(AppLanguage.Japanese, zh, ja);
            AddTranslated(AppLanguage.German, zh, de);
            AddTranslated(AppLanguage.Spanish, zh, es);
        }

        Seven("仅 Windows 支持暂停或恢复进程。",
            "Suspending or resuming processes is only supported on Windows.",
            "프로세스 일시 중지 및 다시 시작은 Windows에서만 지원됩니다.",
            "僅 Windows 支援暫停或恢復進程。",
            "プロセスの一時停止と再開は Windows でのみサポートされています。",
            "Das Anhalten und Fortsetzen von Prozessen wird nur unter Windows unterstützt.",
            "La suspensión y reanudación de procesos solo se admite en Windows.");

        Seven("该进程受保护，不能暂停或恢复。",
            "This process is protected and cannot be suspended or resumed.",
            "이 프로세스는 보호되어 있으므로 일시 중지하거나 다시 시작할 수 없습니다.",
            "該進程受保護，無法暫停或恢復。",
            "このプロセスは保護されているため、一時停止または再開できません。",
            "Dieser Prozess ist geschützt und kann nicht angehalten oder fortgesetzt werden.",
            "Este proceso está protegido y no se puede suspender ni reanudar.");

        Seven("拒绝访问：暂停或恢复此进程可能需要管理员权限。",
            "Access denied: suspending or resuming this process may require administrator privileges.",
            "액세스 거부: 이 프로세스를 일시 중지하거나 다시 시작하려면 관리자 권한이 필요할 수 있습니다.",
            "拒絕存取：暫停或恢復此進程可能需要管理員權限。",
            "アクセスが拒否されました: このプロセスを一時停止または再開するには、管理者権限が必要な場合があります。",
            "Zugriff verweigert: Für das Anhalten oder Fortsetzen dieses Prozesses sind möglicherweise Administratorrechte erforderlich.",
            "Acceso denegado: suspender o reanudar este proceso puede requerir privilegios de administrador.");

        Seven("当前系统不支持暂停或恢复进程。",
            "This system does not support suspending or resuming processes.",
            "현재 시스템은 프로세스 일시 중지 및 다시 시작을 지원하지 않습니다.",
            "目前系統不支援暫停或恢復進程。",
            "このシステムはプロセスの一時停止と再開をサポートしていません。",
            "Dieses System unterstützt das Anhalten und Fortsetzen von Prozessen nicht.",
            "Este sistema no admite la suspensión ni la reanudación de procesos.");

        Seven("暂停或恢复进程失败（NTSTATUS 0x{0:X8}）。",
            "Failed to suspend or resume the process (NTSTATUS 0x{0:X8}).",
            "프로세스 일시 중지 또는 다시 시작 실패(NTSTATUS 0x{0:X8}).",
            "暫停或恢復進程失敗（NTSTATUS 0x{0:X8}）。",
            "プロセスの一時停止または再開に失敗しました（NTSTATUS 0x{0:X8}）。",
            "Anhalten oder Fortsetzen des Prozesses fehlgeschlagen (NTSTATUS 0x{0:X8}).",
            "No se pudo suspender ni reanudar el proceso (NTSTATUS 0x{0:X8}).");

        Seven("仅 Windows 支持窗口操作。",
            "Window actions are only supported on Windows.",
            "창 작업은 Windows에서만 지원됩니다.",
            "僅 Windows 支援視窗操作。",
            "ウィンドウ操作は Windows でのみサポートされています。",
            "Fensteraktionen werden nur unter Windows unterstützt.",
            "Las acciones de ventana solo se admiten en Windows.");

        Seven("该进程受保护，不能执行窗口操作。",
            "This process is protected; window actions cannot be performed.",
            "이 프로세스는 보호되어 있으므로 창 작업을 수행할 수 없습니다.",
            "該進程受保護，無法執行視窗操作。",
            "このプロセスは保護されているため、ウィンドウ操作を実行できません。",
            "Dieser Prozess ist geschützt; Fensteraktionen können nicht ausgeführt werden.",
            "Este proceso está protegido y no se pueden realizar acciones de ventana.");

        Seven("拒绝访问：执行窗口操作可能需要管理员权限。",
            "Access denied: performing window actions may require administrator privileges.",
            "액세스 거부: 창 작업을 수행하려면 관리자 권한이 필요할 수 있습니다.",
            "拒絕存取：執行視窗操作可能需要管理員權限。",
            "アクセスが拒否されました: ウィンドウ操作を実行するには管理者権限が必要な場合があります。",
            "Zugriff verweigert: Für Fensteraktionen sind möglicherweise Administratorrechte erforderlich.",
            "Acceso denegado: realizar acciones de ventana puede requerir privilegios de administrador.");

        Seven("不支持的窗口操作。",
            "Unsupported window action.",
            "지원되지 않는 창 작업입니다.",
            "不支援的視窗操作。",
            "サポートされていないウィンドウ操作です。",
            "Nicht unterstützte Fensteraktion.",
            "Acción de ventana no compatible.");

        Seven("未找到进程 {0} 的可见窗口。",
            "No visible window was found for process {0}.",
            "프로세스 {0}의 표시되는 창을 찾을 수 없습니다.",
            "找不到進程 {0} 的可見視窗。",
            "プロセス {0} の表示可能なウィンドウが見つかりません。",
            "Für Prozess {0} wurde kein sichtbares Fenster gefunden.",
            "No se encontró ninguna ventana visible para el proceso {0}.");

        Seven("无法将进程 {0} 的窗口切换到前台。",
            "Could not bring the window of process {0} to the foreground.",
            "프로세스 {0}의 창을 전경으로 가져올 수 없습니다.",
            "無法將進程 {0} 的視窗切換到前景。",
            "プロセス {0} のウィンドウを前面に表示できませんでした。",
            "Das Fenster von Prozess {0} konnte nicht in den Vordergrund gebracht werden.",
            "No se pudo traer al primer plano la ventana del proceso {0}.");

        Seven("无法向进程 {0} 的窗口发送关闭请求：{1}",
            "Failed to send a close request to the window of process {0}: {1}",
            "프로세스 {0}의 창에 닫기 요청을 보내지 못했습니다: {1}",
            "無法向進程 {0} 的視窗傳送關閉要求：{1}",
            "プロセス {0} のウィンドウに閉じる要求を送信できませんでした: {1}",
            "Die Schließen-Anforderung konnte nicht an das Fenster von Prozess {0} gesendet werden: {1}",
            "No se pudo enviar una solicitud de cierre a la ventana del proceso {0}: {1}");
    }
}
