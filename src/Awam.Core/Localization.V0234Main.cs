namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV0234MainStrings()
    {
        void Seven(string zh, string en, string ko, string zhTw, string ja, string de, string es)
        {
            Add(zh, en, ko);
            AddTranslated(AppLanguage.TraditionalChinese, zh, zhTw);
            AddTranslated(AppLanguage.Japanese, zh, ja);
            AddTranslated(AppLanguage.German, zh, de);
            AddTranslated(AppLanguage.Spanish, zh, es);
        }

        Seven("句柄数异常",
            "Abnormal handle count",
            "핸들 수 비정상",
            "句柄數異常",
            "ハンドル数異常",
            "Ungewöhnlich hohe Handle-Anzahl",
            "Recuento de identificadores anómalo");

        Seven("句柄数异常偏高：{0}（安全阈值 {1}；已观察 {2} 分钟）",
            "Handle count is abnormally high: {0} (safety threshold {1}; observed for {2} min)",
            "핸들 수가 비정상적으로 높음: {0} (안전 임계값 {1}; {2}분 관찰)",
            "句柄數異常偏高：{0}（安全閾值 {1}；已觀察 {2} 分鐘）",
            "ハンドル数が異常に多い：{0}（安全しきい値 {1}、{2} 分間観察）",
            "Handle-Anzahl ist ungewöhnlich hoch: {0} (Sicherheitsgrenze {1}; {2} Min. beobachtet)",
            "Recuento de identificadores anormalmente alto: {0} (umbral de seguridad {1}; observado {2} min)");

        Seven("点击切换刷新频率",
            "Click to change refresh rate",
            "클릭하여 새로 고침 주기 전환",
            "點擊切換重新整理頻率",
            "クリックして更新頻度を切り替え",
            "Klicken, um die Aktualisierungsrate zu ändern",
            "Haga clic para cambiar la frecuencia de actualización");

        Seven("当前",
            "Current",
            "현재",
            "目前",
            "現在",
            "Aktuell",
            "Actual");
    }
}
