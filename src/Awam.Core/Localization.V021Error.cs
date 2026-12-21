namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV021ErrorStrings()
    {
        void Seven(string zh, string en, string ko, string zhTw, string ja, string de, string es)
        {
            Add(zh, en, ko);
            AddTranslated(AppLanguage.TraditionalChinese, zh, zhTw);
            AddTranslated(AppLanguage.Japanese, zh, ja);
            AddTranslated(AppLanguage.German, zh, de);
            AddTranslated(AppLanguage.Spanish, zh, es);
        }

        Seven("Awam · Awa Task Manager",
            "Awam · Awa Task Manager",
            "Awam · Awa Task Manager",
            "Awam · Awa Task Manager",
            "Awam · Awa Task Manager",
            "Awam · Awa Task Manager",
            "Awam · Awa Task Manager");
        Seven("独立实现与致谢",
            "Independent implementation & acknowledgements",
            "독립 구현 및 감사",
            "獨立實作與致謝",
            "独立実装と謝辞",
            "Unabhängige Implementierung & Danksagung",
            "Implementación independiente y agradecimientos");
        Seven("• Awam（Awa Task Manager）是独立的 C# / AwAUI 桌面任务管理器，以 MITNC-1.0（MIT + NO CLAUDE，source-available，非 OSI 开源）许可证发布；仅参考 Argus 公开的产品形态与交互布局进行独立实现，不包含复制其源代码或图片资源。",
            "• Awam (Awa Task Manager) is an independent C# / AwAUI desktop task manager released under the MITNC-1.0 (MIT + NO CLAUDE; source-available, not OSI open source) License; it is an independent implementation that only references Argus's public product form and interaction layout and does not copy its source code or image assets.",
            "• Awam(Awa Task Manager)은 MITNC-1.0(MIT + NO CLAUDE, source-available, OSI 오픈 소스 아님) 라이선스로 배포되는 독립적인 C# / AwAUI 데스크톱 작업 관리자입니다. Argus의 공개된 제품 형태와 상호 작용 레이아웃만 참고하여 독립적으로 구현했으며, 소스 코드나 이미지 리소스를 복사하지 않았습니다.",
            "• Awam（Awa Task Manager）是獨立的 C# / AwAUI 桌面工作管理員，以 MITNC-1.0（MIT + NO CLAUDE，source-available，非 OSI 開源）授權條款發布；僅參考 Argus 公開的產品形態與互動版面進行獨立實作，不包含複製其原始碼或圖片資源。",
            "• Awam（Awa Task Manager）は MITNC-1.0（MIT + NO CLAUDE、source-available、OSI オープンソースではない）ライセンスで公開される独立した C# / AwAUI デスクトップ タスク マネージャーです。Argus の公開された製品形態と操作レイアウトのみを参考に独自に実装しており、そのソースコードや画像リソースは複製していません。",
            "• Awam (Awa Task Manager) ist ein unabhängiger C#-/AwAUI-Desktop-Task-Manager unter der MITNC-1.0-Lizenz (MIT + NO CLAUDE; source-available, kein OSI-Open-Source); die Implementierung orientiert sich lediglich an der öffentlichen Produktform und dem Interaktionslayout von Argus und kopiert weder Quellcode noch Bildressourcen.",
            "• Awam (Awa Task Manager) es un administrador de tareas de escritorio independiente en C# / AwAUI, publicado bajo la licencia MITNC-1.0 (MIT + NO CLAUDE; source-available, no es código abierto OSI); es una implementación independiente que solo toma como referencia la forma de producto y el diseño de interacción públicos de Argus, sin copiar su código fuente ni sus recursos gráficos.");
        Seven("• Argus 是 Ray-lea 使用 Rust 与 GPUI Kit 开发的现代 Windows 任务管理器（AGPL-3.0-or-later）：https://github.com/Ray-lea/Argus",
            "• Argus is a modern Windows task manager by Ray-lea built with Rust and GPUI Kit (AGPL-3.0-or-later): https://github.com/Ray-lea/Argus",
            "• Argus는 Ray-lea가 Rust와 GPUI Kit로 개발한 현대적인 Windows 작업 관리자입니다(AGPL-3.0-or-later): https://github.com/Ray-lea/Argus",
            "• Argus 是 Ray-lea 使用 Rust 與 GPUI Kit 開發的現代 Windows 工作管理員（AGPL-3.0-or-later）：https://github.com/Ray-lea/Argus",
            "• Argus は Ray-lea が Rust と GPUI Kit で開発したモダンな Windows タスク マネージャーです（AGPL-3.0-or-later）：https://github.com/Ray-lea/Argus",
            "• Argus ist ein moderner Windows-Task-Manager von Ray-lea, entwickelt mit Rust und GPUI Kit (AGPL-3.0-or-later): https://github.com/Ray-lea/Argus",
            "• Argus es un administrador de tareas moderno para Windows creado por Ray-lea con Rust y GPUI Kit (AGPL-3.0-or-later): https://github.com/Ray-lea/Argus");
        Seven("• Awam 不是 Argus 官方项目；“Argus”名称与链接仅用于说明设计参考与致谢。",
            "• Awam is not an official Argus project; the name “Argus” and its link are used only to credit the design reference and express acknowledgement.",
            "• Awam은 Argus 공식 프로젝트가 아닙니다. “Argus” 이름과 링크는 디자인 참고 및 감사 표시로만 사용됩니다.",
            "• Awam 不是 Argus 官方專案；「Argus」名稱與連結僅用於說明設計參考與致謝。",
            "• Awam は Argus の公式プロジェクトではありません。「Argus」の名称とリンクはデザインの参考と謝辞を示すためにのみ使用しています。",
            "• Awam ist kein offizielles Argus-Projekt; der Name „Argus“ und der Link dienen lediglich der Nennung der Designreferenz und der Danksagung.",
            "• Awam no es un proyecto oficial de Argus; el nombre «Argus» y su enlace solo se usan para indicar la referencia de diseño y agradecer su inspiración.");
        Seven("• 当前未覆盖：MFT/USN 全局文件枚举，以及需要内核驱动或厂商接口的 CPU 封装功耗、风扇与 SMART 健康度；Windows ARM64 提供 CI 预览构建，安装提供 scripts/install.ps1 与 Inno Setup 安装包 Awam-Setup.exe；这些主要是后续迭代或需真实用户反馈优化的项。",
            "• Not yet covered: MFT/USN global file enumeration, and CPU package power, fan speeds and SMART health that require kernel drivers or vendor interfaces; Windows ARM64 has a CI preview build, and installation offers scripts/install.ps1 plus the Inno Setup installer Awam-Setup.exe; these are mainly items for future iterations or improvement based on real user feedback.",
            "• 현재 미지원: MFT/USN 전체 파일 열거, 그리고 커널 드라이버나 공급업체 인터페이스가 필요한 CPU 패키지 전력, 팬 속도 및 SMART 상태; Windows ARM64는 CI 미리 보기 빌드를 제공하며, 설치용으로 scripts/install.ps1과 Inno Setup 설치 프로그램 Awam-Setup.exe를 제공합니다. 이러한 항목은 주로 향후 반복 작업이나 실제 사용자 피드백을 통한 개선 대상입니다.",
            "• 目前未涵蓋：MFT/USN 全域檔案列舉，以及需要核心驅動程式或廠商介面的 CPU 封裝功耗、風扇與 SMART 健康狀態；Windows ARM64 提供 CI 預覽組建，安裝提供 scripts/install.ps1 與 Inno Setup 安裝程式 Awam-Setup.exe；這些主要是後續迭代或需真實使用者回饋最佳化的項目。",
            "• 現在の未対応点：MFT/USN によるグローバル ファイル列挙、およびカーネル ドライバーやベンダー インターフェイスが必要な CPU パッケージ消費電力、ファン速度、SMART 健全性。Windows ARM64 は CI プレビュー ビルドを提供し、インストールには scripts/install.ps1 と Inno Setup インストーラー Awam-Setup.exe を用意しています。これらは主に今後の反復や実際のユーザー フィードバックに基づく改善項目です。",
            "• Derzeit nicht abgedeckt: globale Dateienaufzählung über MFT/USN sowie CPU-Paketleistung, Lüfter und SMART-Gesundheit, die Kernel-Treiber oder Hersteller-Schnittstellen erfordern; für Windows ARM64 gibt es einen CI-Vorschau-Build, und für die Installation stehen scripts/install.ps1 sowie das Inno-Setup-Installationspaket Awam-Setup.exe bereit; dies sind vor allem Punkte für spätere Iterationen oder Verbesserungen auf Basis von Nutzerfeedback.",
            "• Aún no cubierto: la enumeración global de archivos mediante MFT/USN y la potencia del paquete de CPU, los ventiladores y el estado SMART que requieren controladores del kernel o interfaces del fabricante; Windows ARM64 ofrece una compilación preliminar de CI y la instalación incluye scripts/install.ps1 y el instalador de Inno Setup Awam-Setup.exe; estos son principalmente elementos para futuras iteraciones o mejoras basadas en comentarios de usuarios reales.");
        Seven("采样警告",
            "Sampling warning",
            "샘플링 경고",
            "取樣警告",
            "サンプリング警告",
            "Sampling-Warnung",
            "Advertencia de muestreo");
        Seven("导出诊断",
            "Export diagnostics",
            "진단 내보내기",
            "匯出診斷",
            "診断をエクスポート",
            "Diagnose exportieren",
            "Exportar diagnóstico");
    }
}
