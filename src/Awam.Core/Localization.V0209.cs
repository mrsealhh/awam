namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV0209Strings()
    {
        void Seven(string zh, string en, string ko, string zhTw, string ja, string de, string es)
        {
            Add(zh, en, ko);
            AddTranslated(AppLanguage.TraditionalChinese, zh, zhTw);
            AddTranslated(AppLanguage.Japanese, zh, ja);
            AddTranslated(AppLanguage.German, zh, de);
            AddTranslated(AppLanguage.Spanish, zh, es);
        }

        Seven("未检查文件 {0} 个",
            "Unchecked files: {0}",
            "미검사 파일 {0}개",
            "未檢查檔案 {0} 個",
            "未検査ファイル {0} 件",
            "Nicht geprüfte Dateien: {0}",
            "Archivos no comprobados: {0}");
        Seven("跳过句柄 {0} 个",
            "Skipped handles: {0}",
            "건너뛴 핸들 {0}개",
            "略過控制代碼 {0} 個",
            "スキップしたハンドル {0} 件",
            "Übersprungene Handles: {0}",
            "Identificadores omitidos: {0}");
        Seven("拒绝访问 {0} 项",
            "Access denied: {0}",
            "액세스 거부 {0}건",
            "拒絕存取 {0} 項",
            "アクセス拒否 {0} 件",
            "Zugriff verweigert: {0}",
            "Acceso denegado: {0}");
        Seven("发现 {0} 个占用进程。",
            "Found {0} holding process(es).",
            "점유 프로세스 {0}개를 찾았습니다.",
            "發現 {0} 個佔用處理程序。",
            "占有しているプロセスが {0} 件見つかりました。",
            "{0} haltende Prozesse gefunden.",
            "Se encontraron {0} procesos que retienen el archivo.");
    }
}
