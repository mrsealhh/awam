namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV021UpdateStrings()
    {
        void Seven(string zh, string en, string ko, string zhTw, string ja, string de, string es)
        {
            Add(zh, en, ko);
            AddTranslated(AppLanguage.TraditionalChinese, zh, zhTw);
            AddTranslated(AppLanguage.Japanese, zh, ja);
            AddTranslated(AppLanguage.German, zh, de);
            AddTranslated(AppLanguage.Spanish, zh, es);
        }

        Seven("应用内自动下载与安装更新仅支持 Windows。请在发布页查看并下载适用于当前平台的版本。",
            "In-app automatic download and installation of updates is only supported on Windows. Open the releases page to view and download the build for your platform.",
            "앱 내 자동 다운로드 및 업데이트 설치는 Windows에서만 지원됩니다. 릴리스 페이지에서 현재 플랫폼용 버전을 확인하고 다운로드하세요.",
            "應用程式內自動下載與安裝更新僅支援 Windows。請在發佈頁查看並下載適用於目前平台的版本。",
            "アプリ内での更新の自動ダウンロードとインストールは Windows でのみサポートされています。リリースページで現在のプラットフォーム向けのビルドを確認してダウンロードしてください。",
            "Das automatische Herunterladen und Installieren von Updates in der App wird nur unter Windows unterstützt. Öffnen Sie die Release-Seite, um die Version für Ihre Plattform anzuzeigen und herunterzuladen.",
            "La descarga e instalación automática de actualizaciones dentro de la aplicación solo es compatible con Windows. Abra la página de versiones para ver y descargar la compilación de su plataforma.");
        Seven("更新包在应用前会校验 Authenticode 签名与 SHA-256 摘要（如发布方提供）。",
            "Before applying, the update package is verified for its Authenticode signature and SHA-256 digest (when provided by the publisher).",
            "업데이트 패키지는 적용 전에 Authenticode 서명과 SHA-256 다이제스트(게시자가 제공한 경우)를 검증합니다.",
            "更新套件在套用前會驗證 Authenticode 簽章與 SHA-256 摘要（如發佈方提供）。",
            "更新パッケージは適用前に Authenticode 署名と SHA-256 ダイジェスト（発行元が提供している場合）を検証します。",
            "Vor dem Anwenden wird das Update-Paket auf seine Authenticode-Signatur und seinen SHA-256-Digest geprüft (sofern vom Herausgeber angegeben).",
            "Antes de aplicarse, el paquete de actualización verifica su firma Authenticode y su resumen SHA-256 (cuando el editor lo proporciona).");
        Seven("更新包完整性校验失败：{0}",
            "Update package integrity verification failed: {0}",
            "업데이트 패키지 무결성 검증에 실패했습니다: {0}",
            "更新套件完整性驗證失敗：{0}",
            "更新パッケージの整合性検証に失敗しました：{0}",
            "Integritätsprüfung des Update-Pakets fehlgeschlagen: {0}",
            "Error al verificar la integridad del paquete de actualización: {0}");
        Seven("当前程序位于 Program Files 或只读目录，无法自动更新。请打开发布页面手动下载并替换，或以管理员身份安装到可写目录。",
            "The app is located in Program Files or a read-only folder, so automatic updates are unavailable. Open the releases page to download and replace it manually, or reinstall to a writable folder as administrator.",
            "프로그램이 Program Files 또는 읽기 전용 폴더에 있어 자동 업데이트를 사용할 수 없습니다. 릴리스 페이지를 열어 수동으로 다운로드해 교체하거나 관리자 권한으로 쓰기 가능한 폴더에 설치하세요.",
            "目前程式位於 Program Files 或唯讀目錄，無法自動更新。請開啟發佈頁手動下載並替換，或以管理員身分安裝到可寫入目錄。",
            "プログラムが Program Files または読み取り専用フォルダーにあるため、自動更新は利用できません。リリースページを開いて手動でダウンロードして置き換えるか、管理者として書き込み可能なフォルダーにインストールしてください。",
            "Das Programm befindet sich in Program Files oder einem schreibgeschützten Ordner, daher sind automatische Updates nicht verfügbar. Öffnen Sie die Release-Seite, um es manuell herunterzuladen und zu ersetzen, oder installieren Sie es als Administrator in einem beschreibbaren Ordner.",
            "La aplicación está ubicada en Program Files o en una carpeta de solo lectura, por lo que las actualizaciones automáticas no están disponibles. Abra la página de versiones para descargarla y reemplazarla manualmente, o reinstálela como administrador en una carpeta con permisos de escritura.");
        Seven("无法启动更新程序：{0}",
            "Could not start the updater: {0}",
            "업데이트 프로그램을 시작할 수 없습니다: {0}",
            "無法啟動更新程式：{0}",
            "更新プログラムを起動できませんでした：{0}",
            "Das Updater-Programm konnte nicht gestartet werden: {0}",
            "No se pudo iniciar el actualizador: {0}");
    }
}
