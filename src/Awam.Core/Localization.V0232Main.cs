namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV0232MainStrings()
    {
        void Seven(string zh, string en, string ko, string zhTw, string ja, string de, string es)
        {
            Add(zh, en, ko);
            AddTranslated(AppLanguage.TraditionalChinese, zh, zhTw);
            AddTranslated(AppLanguage.Japanese, zh, ja);
            AddTranslated(AppLanguage.German, zh, de);
            AddTranslated(AppLanguage.Spanish, zh, es);
        }

        Seven("主进程自身：{0}\n其余 {1} 个子进程合计：{2}",
            "Main process itself: {0}\nOther {1} child processes total: {2}",
            "주 프로세스 자체: {0}\n나머지 하위 프로세스 {1}개 합계: {2}",
            "主處理程序自身：{0}\n其餘 {1} 個子處理程序合計：{2}",
            "メインプロセス自身：{0}\n残り {1} 個の子プロセス合計：{2}",
            "Hauptprozess selbst: {0}\nSumme der übrigen {1} untergeordneten Prozesse: {2}",
            "Proceso principal: {0}\nTotal de los otros {1} procesos secundarios: {2}");

        Seven("主进程自身",
            "Main process itself",
            "주 프로세스 자체",
            "主處理程序自身",
            "メインプロセス自身",
            "Hauptprozess selbst",
            "Proceso principal");

        Seven("其余 {0} 个子进程合计",
            "Other {0} child processes total",
            "나머지 하위 프로세스 {0}개 합계",
            "其餘 {0} 個子處理程序合計",
            "残り {0} 個の子プロセス合計",
            "Summe der übrigen {0} untergeordneten Prozesse",
            "Total de los otros {0} procesos secundarios");
    }
}
