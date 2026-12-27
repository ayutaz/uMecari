using System;
using System.Collections.Generic;
using UnityEngine;

// Copy this file and the exported JSON Lines (renamed .txt) to a project without uMecari.
// Select Parentheses when exporting. The label deliberately disables rich text.
public sealed class OfflineDialogue : MonoBehaviour
{
    [Serializable]
    public sealed class Span { public int start, end; public string reading; }

    [Serializable]
    public sealed class Line
    {
        public int schemaVersion;
        public Span[] ruby;
        public int[] hiddenRubyStarts;
        public string id, locale, text, display, braille;
    }

    public TextAsset dialogue;
    public int index;
    public bool showBraille;
    [Tooltip("Optional font with Unicode braille coverage. On Windows the sample also tries the installed Segoe UI Symbol.")]
    public Font brailleFont;
    Font systemSymbols;
    bool triedSystemSymbols;
    GUIStyle cells;

    bool CanShowCells(string value)
    {
        if (!brailleFont && !triedSystemSymbols)
        {
            triedSystemSymbols = true;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            systemSymbols = Font.CreateDynamicFontFromOSFont("Segoe UI Symbol", 42);
#endif
        }
        Font selected = brailleFont ? brailleFont : systemSymbols;
        if (!selected) return false;
        foreach (char c in value)
            if (c != '\n' && c != '\r' && !selected.HasCharacter(c)) return false;
        cells ??= new GUIStyle(style) { fontSize = 42 };
        cells.font = selected;
        return true;
    }

    void OnDestroy()
    {
        if (systemSymbols) Destroy(systemSymbols);
    }
    readonly List<Line> lines = new List<Line>();
    GUIStyle style, caption, action;
    public bool typewriter;
    int previous = -1;
    float started;
    Vector2 scroll;

    internal static float PanelHeight(float requested, float screen) =>
        Math.Min(Math.Max(210f, requested), Math.Max(0f, screen - 24f));

    // The display mode is plain text. Reveal the base and its reading together.
    public static string Reveal(Line line, int count)
    {
        if (count >= line.text.Length) return line.display;
        if (count <= 0) return "";
        int stop = 0;
        var boundaries = System.Globalization.StringInfo.ParseCombiningCharacters(line.text);
        foreach (var i in boundaries)
        {
            if (i > count) break;
            // Unity Mono's StringInfo predates extended grapheme clusters. Keep common
            // Japanese marks, joined emoji, skin tones, flag pairs and CRLF together.
            if (i > 0 && Joined(line.text, i)) continue;
            stop = i;
        }
        int extra = 0;
        foreach (var span in line.ruby ?? Array.Empty<Span>())
        {
            if (stop <= span.start) break;
            // A hidden reading can look exactly like literal text after the word.
            // New exports provide the sorted UTF-16 starts. Older exports omit them.
            if (line.hiddenRubyStarts != null && Array.BinarySearch(line.hiddenRubyStarts, span.start) >= 0)
                continue;
            if (stop < span.end) { stop = span.start; break; }
            string suffix = "(" + span.reading + ")";
            int pos = span.end + extra;
            if (pos + suffix.Length <= line.display.Length &&
                string.CompareOrdinal(line.display, pos, suffix, 0, suffix.Length) == 0)
                extra += suffix.Length;
        }
        return line.display.Substring(0, Math.Min(stop + extra, line.display.Length));
    }

    static bool Joined(string text, int index)
    {
        int value = char.ConvertToUtf32(text, index);
        if (value == 0x200D || text[index - 1] == '\u200D' || value == 0xFF9E || value == 0xFF9F ||
            (value >= 0x1F3FB && value <= 0x1F3FF) || (value >= 0xE0100 && value <= 0xE01EF) ||
            (value == '\n' && text[index - 1] == '\r')) return true;
        if (value < 0x1F1E6 || value > 0x1F1FF) return false;
        int flags = 0;
        for (int i = index - 2; i >= 0 && char.IsSurrogatePair(text, i); i -= 2)
        {
            int previous = char.ConvertToUtf32(text, i);
            if (previous < 0x1F1E6 || previous > 0x1F1FF) break;
            flags++;
        }
        return flags % 2 != 0;
    }

    static void Fill(Rect rect, Color color)
    {
        Color original = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = original;
    }

    void Awake()
    {
        if (!dialogue) return;
        foreach (string json in dialogue.text.Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(json)) continue;
            var line = JsonUtility.FromJson<Line>(json);
            if (line.schemaVersion != 1 || line.text == null || line.display == null)
                throw new FormatException("Unsupported dialogue format.");
            lines.Add(line);
        }
    }

    void OnGUI()
    {
        if (lines.Count == 0) return;
        style ??= new GUIStyle(GUI.skin.label) { richText = false, wordWrap = true, fontSize = 26,
            alignment = TextAnchor.MiddleLeft, normal = { textColor = new Color(0.96f, 0.97f, 1f) } };
        caption ??= new GUIStyle(style) { fontSize = 14, normal = { textColor = new Color(.56f, .88f, .81f) } };
        action ??= new GUIStyle(caption) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.black } };
        var line = lines[Mathf.Clamp(index, 0, lines.Count - 1)];
        if (previous != index) { previous = index; scroll = Vector2.zero; started = Time.unscaledTime; }
        bool requested = showBraille && !string.IsNullOrEmpty(line.braille);
        bool available = requested && CanShowCells(line.braille);
        GUIStyle content = available ? cells : style;
        string value = available ? line.braille : requested ? line.text + "\n点字フォントを設定してください。" :
            typewriter ? Reveal(line, (int)((Time.unscaledTime - started) * 15)) : line.display;
        float w = Mathf.Max(120, Mathf.Min(740, Screen.width - 36)), x = (Screen.width - w) / 2;
        var full = new GUIContent(requested ? value : line.display);
        float h = PanelHeight(content.CalcHeight(full, w - 60) + 140, Screen.height);
        float y = Mathf.Max(12, (Screen.height - h) / 2);
        var mint = new Color(.56f, .88f, .81f);
        Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(.035f, .07f, .12f));
        Fill(new Rect(x, y, w, h), new Color(.08f, .14f, .21f));
        Fill(new Rect(x, y, 4, h), mint);
        GUI.Label(new Rect(x + 28, y + 16, w - 56, 30), $"日本語    /    {line.id}", caption);
        // Keep navigation outside the scroll view. Measure the final line so
        // that typewriter progress does not keep changing the wrapping width.
        var viewport = new Rect(x + 28, y + 46, w - 60, Mathf.Max(1, h - 114));
        if (content.CalcHeight(full, viewport.width) > viewport.height)
        {
            float width = Mathf.Max(1, viewport.width - GUI.skin.verticalScrollbar.fixedWidth -
                GUI.skin.verticalScrollbar.margin.left - 4);
            var body = new Rect(0, 0, width, content.CalcHeight(full, width));
            scroll = GUI.BeginScrollView(viewport, scroll, body, false, true);
            GUI.Label(body, value, content);
            GUI.EndScrollView();
        }
        else GUI.Label(viewport, value, content);
        GUI.Label(new Rect(x + 28, y + h - 58, w - 160, 34), $"{index + 1}   /   {lines.Count}", caption);
        var button = new Rect(x + w - 128, y + h - 58, 98, 34);
        Fill(button, mint);
        if (GUI.Button(button, "次へ  >", action)) index = (index + 1) % lines.Count;
    }
}
