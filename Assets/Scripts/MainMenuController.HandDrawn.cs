using System.IO;
using MugsTech.Style;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Settings ▸ "Hand-drawn style": the Video style's own fields — the page
/// colour, the accent and a font file for card text (and the presenter's
/// image folder). Built at runtime like the other Settings rows (no scene
/// edit) and saved to PlayerPrefs as they change; a take reads them once,
/// when it begins (<see cref="VideoStyle.BeginTake"/>). They change nothing
/// while Video style is Classic.
/// </summary>
public partial class MainMenuController
{
    TMP_InputField handDrawnPresenterInput;
    Button         handDrawnPresenterBrowseButton;
    TMP_InputField handDrawnFontInput;
    Button         handDrawnFontBrowseButton;
    TMP_InputField handDrawnPageInput;
    TMP_InputField handDrawnAccentInput;

    void EnsureHandDrawnControls()
    {
        if (handDrawnPresenterInput == null)
            BuildPathControls("HandDrawnPresenter", out handDrawnPresenterInput, out handDrawnPresenterBrowseButton);
        if (handDrawnFontInput == null)
            BuildPathControls("HandDrawnFont", out handDrawnFontInput, out handDrawnFontBrowseButton);

        Canvas canvas = GetComponentInChildren<Canvas>();
        if (canvas == null) return;
        if (handDrawnPageInput == null)
            handDrawnPageInput = UITheme.MakeInput(canvas.transform, "HandDrawnPageInput", "");
        if (handDrawnAccentInput == null)
            handDrawnAccentInput = UITheme.MakeInput(canvas.transform, "HandDrawnAccentInput", "");
    }

    void WireHandDrawnRows()
    {
        if (handDrawnPresenterInput != null)
        {
            handDrawnPresenterInput.onEndEdit.AddListener(OnHandDrawnPresenterChanged);
            handDrawnPresenterInput.text = PlayerPrefs.GetString(VideoStyle.PresenterFolderPrefKey, "");
            MarkField(handDrawnPresenterInput, FolderProblem(handDrawnPresenterInput.text));
        }
        if (handDrawnPresenterBrowseButton != null)
            handDrawnPresenterBrowseButton.onClick.AddListener(OnHandDrawnPresenterBrowseClicked);

        if (handDrawnFontInput != null)
        {
            handDrawnFontInput.onEndEdit.AddListener(OnHandDrawnFontChanged);
            handDrawnFontInput.text = PlayerPrefs.GetString(VideoStyle.FontFilePrefKey, "");
            MarkField(handDrawnFontInput, FontFileProblem(handDrawnFontInput.text));
        }
        if (handDrawnFontBrowseButton != null)
            handDrawnFontBrowseButton.onClick.AddListener(OnHandDrawnFontBrowseClicked);

        if (handDrawnPageInput != null)
        {
            handDrawnPageInput.onEndEdit.AddListener(v => OnHandDrawnColourChanged(handDrawnPageInput, VideoStyle.PageColorPrefKey, v));
            handDrawnPageInput.text = PlayerPrefs.GetString(VideoStyle.PageColorPrefKey, "");
            MarkField(handDrawnPageInput, ColourProblem(handDrawnPageInput.text));
        }
        if (handDrawnAccentInput != null)
        {
            handDrawnAccentInput.onEndEdit.AddListener(v => OnHandDrawnColourChanged(handDrawnAccentInput, VideoStyle.AccentPrefKey, v));
            handDrawnAccentInput.text = PlayerPrefs.GetString(VideoStyle.AccentPrefKey, "");
            MarkField(handDrawnAccentInput, ColourProblem(handDrawnAccentInput.text));
        }
    }

    // A path typed without clicking out still counts (FlushPathFields).
    void FlushHandDrawnFields()
    {
        if (handDrawnPresenterInput != null) OnHandDrawnPresenterChanged(handDrawnPresenterInput.text);
        if (handDrawnFontInput != null) OnHandDrawnFontChanged(handDrawnFontInput.text);
        if (handDrawnPageInput != null) OnHandDrawnColourChanged(handDrawnPageInput, VideoStyle.PageColorPrefKey, handDrawnPageInput.text);
        if (handDrawnAccentInput != null) OnHandDrawnColourChanged(handDrawnAccentInput, VideoStyle.AccentPrefKey, handDrawnAccentInput.text);
    }

    // ---- The presenter's image folder ---------------------------------------------------

    void OnHandDrawnPresenterChanged(string value)
    {
        string trimmed = string.IsNullOrWhiteSpace(value) ? "" : value.Trim();
        SaveOrClear(VideoStyle.PresenterFolderPrefKey, trimmed);
        if (handDrawnPresenterInput != null && handDrawnPresenterInput.text != trimmed) handDrawnPresenterInput.text = trimmed;
        MarkField(handDrawnPresenterInput, FolderProblem(trimmed));
    }

    void OnHandDrawnPresenterBrowseClicked()
    {
        string current = handDrawnPresenterInput != null ? handDrawnPresenterInput.text : "";
        string startDir = !string.IsNullOrWhiteSpace(current) && Directory.Exists(current) ? current : "";
        string picked = TryPickFolderPath("Pick the Hand-drawn presenter's image folder (Neutral.png, Smirk.png, …)", startDir);
        if (!string.IsNullOrEmpty(picked)) OnHandDrawnPresenterChanged(picked);
    }

    static bool FolderProblem(string path) => !string.IsNullOrWhiteSpace(path) && !Directory.Exists(path.Trim());

    // ---- The font file ------------------------------------------------------------------

    void OnHandDrawnFontChanged(string value)
    {
        string trimmed = string.IsNullOrWhiteSpace(value) ? "" : value.Trim();
        SaveOrClear(VideoStyle.FontFilePrefKey, trimmed);
        if (handDrawnFontInput != null && handDrawnFontInput.text != trimmed) handDrawnFontInput.text = trimmed;
        MarkField(handDrawnFontInput, FontFileProblem(trimmed));
    }

    void OnHandDrawnFontBrowseClicked()
    {
        string picked = TryPickFontFile();
        if (!string.IsNullOrEmpty(picked)) OnHandDrawnFontChanged(picked);
    }

    static bool FontFileProblem(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;   // blank = the cards' own font
        string ext = Path.GetExtension(path.Trim()).ToLowerInvariant();
        return !File.Exists(path.Trim()) || (ext != ".ttf" && ext != ".otf");
    }

    static string TryPickFontFile()
    {
#if STANDALONE_FILE_BROWSER
        var ext = new[] { new SFB.ExtensionFilter("Font", "ttf", "otf") };
        var picked = SFB.StandaloneFileBrowser.OpenFilePanel("Pick a font file for Hand-drawn card text", "", ext, false);
        return (picked != null && picked.Length > 0) ? picked[0] : "";
#elif UNITY_EDITOR
        return UnityEditor.EditorUtility.OpenFilePanel("Pick a font file for Hand-drawn card text", "", "ttf,otf");
#else
        return "";
#endif
    }

    // ---- The two colours ----------------------------------------------------------------

    void OnHandDrawnColourChanged(TMP_InputField field, string prefKey, string value)
    {
        string trimmed = string.IsNullOrWhiteSpace(value) ? "" : value.Trim();
        bool problem = ColourProblem(trimmed);
        // Only a colour that reads is saved; a typo keeps the last good one
        // (the field turns red), and blank goes back to the style's default.
        if (!problem)
        {
            string hex = trimmed.Length > 0 && VideoStyle.TryParseHex(trimmed, out Color c) ? VideoStyle.ToHex(c) : "";
            SaveOrClear(prefKey, hex);
            if (field != null && field.text != hex) field.text = hex;
        }
        MarkField(field, problem);
    }

    static bool ColourProblem(string text) =>
        !string.IsNullOrWhiteSpace(text) && !VideoStyle.TryParseHex(text, out _);

    // ---- Shared -------------------------------------------------------------------------

    static void SaveOrClear(string prefKey, string value)
    {
        if (string.IsNullOrEmpty(value)) PlayerPrefs.DeleteKey(prefKey);
        else PlayerPrefs.SetString(prefKey, value);
        PlayerPrefs.Save();
    }

    // The field turns red when what it holds can't be used (like the Music folder's).
    static void MarkField(TMP_InputField field, bool problem)
    {
        if (field != null && field.targetGraphic is Image bg)
            bg.color = problem ? UITheme.FieldError : UITheme.Field;
    }

    // ---- Layout (called from BuildSettingsPanel) ----------------------------------------

    void BuildHandDrawnSettings(Transform window)
    {
        if (handDrawnPresenterInput == null && handDrawnFontInput == null && handDrawnPageInput == null) return;

        var divider = UITheme.NewRect("HandDrawnDivider", window).gameObject.AddComponent<Image>();
        divider.color = UITheme.Divider;
        UITheme.Size(divider, height: 1f);

        UITheme.MakeText(window, "HandDrawnHeading", "Hand-drawn style", UITheme.TextRole.Heading);

        FolderRow(window, "Presenter", handDrawnPresenterInput, handDrawnPresenterBrowseButton, "Blank = the current presenter",
            "A folder with one image per emotion name (Neutral.png, Smirk.png, …). An emotion without an image shows Neutral.");
        FolderRow(window, "Font file", handDrawnFontInput, handDrawnFontBrowseButton, "Blank = the cards' own font",
            "A .ttf or .otf for card text when Video style is Hand-drawn. Glyphs it lacks come from the cards' own font.");

        if (handDrawnPageInput == null || handDrawnAccentInput == null) return;
        var block = UITheme.MakeColumn(window, "HandDrawnColours", 4f);
        var row = UITheme.MakeRow(block, "Row");
        UITheme.Size(UITheme.MakeText(row, "PageLabel", "Page colour", UITheme.TextRole.Label), width: FolderLabelWidth);
        Take(handDrawnPageInput, row);
        UITheme.Size(handDrawnPageInput, width: 0f, height: UITheme.ControlHeight, flexWidth: 1f);
        if (handDrawnPageInput.placeholder is TMP_Text pagePh) pagePh.text = VideoStyle.ToHex(VideoStyleProfile.DefaultPageColor) + " (default)";
        UITheme.Size(UITheme.MakeText(row, "AccentLabel", "Accent", UITheme.TextRole.Label), width: 110f);
        Take(handDrawnAccentInput, row);
        UITheme.Size(handDrawnAccentInput, width: 0f, height: UITheme.ControlHeight, flexWidth: 1f);
        if (handDrawnAccentInput.placeholder is TMP_Text accentPh) accentPh.text = VideoStyle.ToHex(VideoStyleProfile.DefaultAccent) + " (default)";

        var hintRow = UITheme.MakeRow(block, "HintRow", height: 22f);
        UITheme.Size(UITheme.NewRect("Indent", hintRow), width: FolderLabelWidth);
        UITheme.Size(UITheme.MakeText(hintRow, "Hint",
            "Hex colours (#RRGGBB) for the flat page and the one accent. Blank = the default. Read when a take starts.",
            UITheme.TextRole.Small), width: 0f, flexWidth: 1f);
    }
}
