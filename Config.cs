using System.ComponentModel;

namespace ChaosChess;

public sealed class Config
{
    [Description("Включить плагин ChaosChess.")]
    public bool Enabled { get; set; } = true;

    [Description("Сделать компьютеры в Лайтах (LczComputerRoom) и Офисах (EzOfficeSmall/Large/Storied) играбельными.")]
    public bool EnableWorldComputers { get; set; } = true;

    [Description("Разрешить живым игрокам открывать шахматы командой .chess откуда угодно. Вне этого режима работают только точки command и both.")]
    public bool AllowChessCommandAnywhere { get; set; } = false;

    [Description("Включить точки из points.yml, созданные через chesspoint.")]
    public bool EnableChessPoints { get; set; } = true;

    [Description("Разрешить SCP с управлением от первого лица играть через ПК, точки и команду .chess.")]
    public bool AllowScpComputers { get; set; } = true;

    [Description("Открывать шахматы из консоли для наблюдателей.")]
    public bool AllowSpectators { get; set; } = true;

    [Description("Показывать над занятым монитором табличку с последним ходом.")]
    public bool ShowStationStatus { get; set; } = true;

    [Description("Разрешить также запуск с карты Повстанцев Хаоса (false = карта Хаоса остаётся ванильной со змейкой).")]
    public bool AllowChaosKeycardTrigger { get; set; } = true;

    [Description("Интенсивность Slowness (0-99) для перехвата WASD. 94 = ~0.23 м/с.")]
    public byte SlownessIntensity { get; set; } = 94;

    [Description("Интенсивность HeavyFooted (0-99) для перехвата Space.")]
    public byte HeavyFootedIntensity { get; set; } = 94;

    [Description("Максимальный сдвиг от якоря (в метрах) перед мягким возвратом.")]
    public float AnchorMaxDrift { get; set; } = 0.55f;

    [Description("Чувствительность виртуального курсора в меню (процентов экрана на градус поворота).")]
    public float MenuCursorSensitivity { get; set; } = 1.2f;

    [Description("Включить виртуальный курсор в меню.")]
    public bool EnableVirtualMenuCursor { get; set; } = true;

    [Description("Включить стерео-звук через два SpeakerToy по бокам компьютера.")]
    public bool EnableStereoSound { get; set; } = true;

    [Description("Громкость динамиков SpeakerToy (0.0 - 1.0).")]
    public float SoundVolume { get; set; } = 0.65f;

    [Description("Если true — звук слышит только игрок. При false звук игры идёт от монитора.")]
    public bool AudioOnlyForPlayer { get; set; } = true;
    public bool EnableChat { get; set; } = true;
    public bool ChatGlobal { get; set; } = true;
    public bool ChatDirect { get; set; } = true;
    public bool ChatGroups { get; set; } = true;
    public bool ChatChannels { get; set; } = true;
    public bool ChatInvites { get; set; } = true;
    public bool ChatReactions { get; set; } = true;
    public bool ChatPresence { get; set; } = true;
    public bool ChatNotifications { get; set; } = true;
    [Description("Общий чат между портами одного компьютера. Включайте только для доверенных серверов.")]
    public bool ChatSharePorts { get; set; } = false;

    [Description("Необязательный путь к stockfish.exe для игры с реальным Stockfish (иначе работает встроенный ChaosEngine).")]
    public string StockfishPath { get; set; } = "";

    [Description("Бюджет Stockfish на позицию в миллисекундах (100–3000).")]
    public int ReviewMilliseconds { get; set; } = 450;
}
