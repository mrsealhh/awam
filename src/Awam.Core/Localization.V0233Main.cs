namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV0233MainStrings()
    {
        void Seven(string zh, string en, string ko, string zhTw, string ja, string de, string es)
        {
            Add(zh, en, ko);
            AddTranslated(AppLanguage.TraditionalChinese, zh, zhTw);
            AddTranslated(AppLanguage.Japanese, zh, ja);
            AddTranslated(AppLanguage.German, zh, de);
            AddTranslated(AppLanguage.Spanish, zh, es);
        }

        Seven("打开主页面",
            "Open main page",
            "기본 페이지 열기",
            "開啟主頁面",
            "メインページを開く",
            "Hauptseite öffnen",
            "Abrir página principal");
    }
}
