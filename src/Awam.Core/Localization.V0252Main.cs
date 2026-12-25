namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV0252MainStrings()
    {
        void Seven(string zh, string en, string ko, string zhTw, string ja, string de, string es)
        {
            Add(zh, en, ko);
            AddTranslated(AppLanguage.TraditionalChinese, zh, zhTw);
            AddTranslated(AppLanguage.Japanese, zh, ja);
            AddTranslated(AppLanguage.German, zh, de);
            AddTranslated(AppLanguage.Spanish, zh, es);
        }

        Seven("日志与诊断",
            "Logs & diagnostics",
            "로그 및 진단",
            "記錄與診斷",
            "ログと診断",
            "Protokolle & Diagnose",
            "Registros y diagnóstico");
        Seven("复制日志路径",
            "Copy log path",
            "로그 경로 복사",
            "複製記錄路徑",
            "ログ パスをコピー",
            "Protokollpfad kopieren",
            "Copiar ruta de registros");
        Seven("打开日志目录",
            "Open logs folder",
            "로그 폴더 열기",
            "開啟記錄資料夾",
            "ログ フォルダーを開く",
            "Protokollordner öffnen",
            "Abrir carpeta de registros");
        Seven("日志目录：{0}",
            "Logs folder: {0}",
            "로그 폴더: {0}",
            "記錄資料夾：{0}",
            "ログ フォルダー: {0}",
            "Protokollordner: {0}",
            "Carpeta de registros: {0}");
        Seven("遇到问题请导出诊断信息，或上传日志目录中的 errors.log 与 awaui-win32.log 以协助定位。",
            "If you hit a problem, export diagnostics or upload errors.log and awaui-win32.log from the logs folder to help us diagnose it.",
            "문제가 발생하면 진단 정보를 내보내거나 로그 폴더의 errors.log와 awaui-win32.log를 업로드해 주세요.",
            "遇到問題請匯出診斷資訊，或上傳記錄資料夾中的 errors.log 與 awaui-win32.log 以協助定位。",
            "問題が発生した場合は診断情報をエクスポートするか、ログ フォルダーの errors.log と awaui-win32.log をアップロードしてください。",
            "Bei Problemen bitte Diagnose exportieren oder errors.log und awaui-win32.log aus dem Protokollordner hochladen.",
            "Si tienes un problema, exporta el diagnóstico o sube errors.log y awaui-win32.log de la carpeta de registros.");
        Seven("已复制日志路径。",
            "Log path copied.",
            "로그 경로를 복사했습니다.",
            "已複製記錄路徑。",
            "ログ パスをコピーしました。",
            "Protokollpfad kopiert.",
            "Ruta de registros copiada.");
    }
}
