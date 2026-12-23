namespace Awam.Core;

public static partial class Localizer
{
    static partial void AddV0250MainStrings()
    {
        void Seven(string zh, string en, string ko, string zhTw, string ja, string de, string es)
        {
            Add(zh, en, ko);
            AddTranslated(AppLanguage.TraditionalChinese, zh, zhTw);
            AddTranslated(AppLanguage.Japanese, zh, ja);
            AddTranslated(AppLanguage.German, zh, de);
            AddTranslated(AppLanguage.Spanish, zh, es);
        }

        Seven("现代风格",
            "Modern style",
            "모던 스타일",
            "現代風格",
            "モダン スタイル",
            "Moderner Stil",
            "Estilo moderno");
        Seven("原版风格",
            "Original style",
            "원본 스타일",
            "原版風格",
            "オリジナル スタイル",
            "Originalstil",
            "Estilo original");
        Seven("选择 GPU 图表",
            "Choose GPU chart",
            "GPU 차트 선택",
            "選擇 GPU 圖表",
            "GPU チャートを選択",
            "GPU-Diagramm auswählen",
            "Elegir gráfico de GPU");
        Seven("视频解码",
            "Video Decode",
            "비디오 디코딩",
            "視訊解碼",
            "ビデオ デコード",
            "Videodecodierung",
            "Decodificación de vídeo");
        Seven("视频编码",
            "Video Encode",
            "비디오 인코딩",
            "視訊編碼",
            "ビデオ エンコード",
            "Videocodierung",
            "Codificación de vídeo");
        Seven("视频处理",
            "Video Processing",
            "비디오 처리",
            "視訊處理",
            "ビデオ処理",
            "Videoverarbeitung",
            "Procesamiento de vídeo");
        Seven("计算",
            "Compute",
            "연산",
            "運算",
            "コンピュート",
            "Compute",
            "Cómputo");
        Seven("叠加",
            "Overlay",
            "오버레이",
            "疊加",
            "オーバーレイ",
            "Overlay",
            "Superposición");
        Seven("其他",
            "Other",
            "기타",
            "其他",
            "その他",
            "Sonstiges",
            "Otros");
        Seven("专用 GPU 内存",
            "Dedicated GPU memory",
            "전용 GPU 메모리",
            "專用 GPU 記憶體",
            "専用 GPU メモリ",
            "Dedizierter GPU-Speicher",
            "Memoria de GPU dedicada");
        Seven("共享 GPU 内存",
            "Shared GPU memory",
            "공유 GPU 메모리",
            "共享 GPU 記憶體",
            "共有 GPU メモリ",
            "Gemeinsamer GPU-Speicher",
            "Memoria de GPU compartida");
        Seven("GPU 内存",
            "GPU memory",
            "GPU 메모리",
            "GPU 記憶體",
            "GPU メモリ",
            "GPU-Speicher",
            "Memoria de GPU");
        Seven("显存频率",
            "Memory clock",
            "메모리 클럭",
            "記憶體時脈",
            "メモリ クロック",
            "Speichertakt",
            "Reloj de memoria");
        Seven("风扇转速",
            "Fan speed",
            "팬 속도",
            "風扇轉速",
            "ファン速度",
            "Lüfterdrehzahl",
            "Velocidad del ventilador");
        Seven("驱动版本",
            "Driver version",
            "드라이버 버전",
            "驅動程式版本",
            "ドライバー バージョン",
            "Treiberversion",
            "Versión del controlador");
        Seven("驱动日期",
            "Driver date",
            "드라이버 날짜",
            "驅動程式日期",
            "ドライバーの日付",
            "Treiberdatum",
            "Fecha del controlador");
        Seven("DirectX 版本",
            "DirectX version",
            "DirectX 버전",
            "DirectX 版本",
            "DirectX バージョン",
            "DirectX-Version",
            "Versión de DirectX");
        Seven("物理位置",
            "Physical location",
            "물리적 위치",
            "實體位置",
            "物理的な場所",
            "Physischer Standort",
            "Ubicación física");
        Seven("为硬件保留的内存",
            "Hardware reserved memory",
            "하드웨어 예약 메모리",
            "為硬體保留的記憶體",
            "ハードウェア予約メモリ",
            "Für Hardware reservierter Speicher",
            "Memoria reservada para hardware");
        Seven("PCI 总线 {0}、设备 {1}、功能 {2}",
            "PCI bus {0}, device {1}, function {2}",
            "PCI 버스 {0}, 장치 {1}, 기능 {2}",
            "PCI 匯流排 {0}、裝置 {1}、功能 {2}",
            "PCI バス {0}、デバイス {1}、ファンクション {2}",
            "PCI-Bus {0}, Gerät {1}, Funktion {2}",
            "Bus PCI {0}, dispositivo {1}, función {2}");
        Seven("共享 GPU 内存使用量",
            "Shared GPU memory usage",
            "공유 GPU 메모리 사용량",
            "共享 GPU 記憶體使用量",
            "共有 GPU メモリ使用量",
            "Gemeinsame GPU-Speichernutzung",
            "Uso de memoria de GPU compartida");
        Seven("专用 GPU 内存使用量",
            "Dedicated GPU memory usage",
            "전용 GPU 메모리 사용량",
            "專用 GPU 記憶體使用量",
            "専用 GPU メモリ使用量",
            "Dedizierte GPU-Speichernutzung",
            "Uso de memoria de GPU dedicada");
        Seven("Windows 原版风格性能页",
            "Windows original-style Performance page",
            "Windows 원본 스타일 성능 페이지",
            "Windows 原版風格效能頁面",
            "Windows オリジナル スタイルのパフォーマンス ページ",
            "Leistungsseite im Windows-Originalstil",
            "Página de rendimiento al estilo original de Windows");
        Seven("性能页风格",
            "Performance page style",
            "성능 페이지 스타일",
            "效能頁風格",
            "パフォーマンス ページのスタイル",
            "Stil der Leistungsseite",
            "Estilo de la página de rendimiento");
        Seven("使用接近 Windows 任务管理器的白底小图、引擎网格与硬件属性布局；关闭则使用 Awam 现代卡片风格。",
            "Uses a Windows Task Manager-style layout with light small charts, engine grids and hardware attributes; turn off for Awam's modern card style.",
            "Windows 작업 관리자에 가까운 밝은 배경의 작은 차트, 엔진 그리드, 하드웨어 속성 레이아웃을 사용합니다. 끄면 Awam의 모던 카드 스타일을 사용합니다.",
            "使用接近 Windows 工作管理員的白底小圖、引擎網格與硬體屬性版面；關閉則使用 Awam 現代卡片風格。",
            "Windows タスク マネージャーに近い明るい背景の小型チャート、エンジン グリッド、ハードウェア属性レイアウトを使用します。オフにすると Awam のモダン カード スタイルになります。",
            "Verwendet ein Layout ähnlich dem Windows Task-Manager mit hellen kleinen Diagrammen, Engine-Rastern und Hardwareattributen; ausgeschaltet erscheint Awams moderner Kartenstil.",
            "Usa un diseño similar al Administrador de tareas de Windows con gráficos pequeños sobre fondo claro, cuadrículas de motores y atributos de hardware; desactívalo para el estilo de tarjetas moderno de Awam.");
    }
}
