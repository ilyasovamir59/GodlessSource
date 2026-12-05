using UnityEngine;

/// <summary>
/// Общий шрифт игры — DoodleCry (Assets/Resources/Fonts/DoodleCry.ttf).
/// В шрифте только латиница, цифры и ( ) + , - . : ; = ? ! « » — тексты UI пишем этими символами.
/// Если файла нет, берётся встроенный LegacyRuntime.
/// </summary>
public static class GameFont
{
    static Font font;
    static bool isDoodle;

    /// <summary>DoodleCry визуально мельче Arial при том же размере — все размеры текста умножаются на это.</summary>
    public static float SizeScale { get { Get(); return isDoodle ? 1.55f : 1f; } }

    public static int Size(int size) => Mathf.RoundToInt(size * SizeScale);

    public static Font Get()
    {
        if (font == null)
        {
            font = Resources.Load<Font>("Fonts/DoodleCry");
            isDoodle = font != null;
        }
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return font;
    }
}
