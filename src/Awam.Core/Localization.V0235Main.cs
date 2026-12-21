namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV0235MainStrings()
    {
        void Seven(string zh, string en, string ko, string zhTw, string ja, string de, string es)
        {
            Add(zh, en, ko);
            AddTranslated(AppLanguage.TraditionalChinese, zh, zhTw);
            AddTranslated(AppLanguage.Japanese, zh, ja);
            AddTranslated(AppLanguage.German, zh, de);
            AddTranslated(AppLanguage.Spanish, zh, es);
        }

        Seven("内存占用前 3",
            "Top 3 memory use",
            "메모리 사용 상위 3",
            "記憶體佔用前 3",
            "メモリ使用量トップ 3",
            "Top 3 Speichernutzung",
            "Top 3 de uso de memoria");

        Seven("内存前三：{0}",
            "Top 3 memory: {0}",
            "메모리 상위 3: {0}",
            "記憶體前三：{0}",
            "メモリ上位 3：{0}",
            "Speicher-Top-3: {0}",
            "Top 3 de memoria: {0}");

        Seven("更新仍在下载中，请等待下载完成后再应用。",
            "The update is still downloading; wait for it to finish before applying.",
            "업데이트가 아직 다운로드 중입니다. 완료된 후 적용하세요.",
            "更新仍在下載中，請等待下載完成後再套用。",
            "更新はまだダウンロード中です。完了してから適用してください。",
            "Das Update wird noch heruntergeladen; warten Sie, bis der Download abgeschlossen ist.",
            "La actualización aún se está descargando; espere a que termine para aplicarla.");
    }
}
