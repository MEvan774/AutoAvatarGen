using TMPro;
using UnityEngine.UI;

/// <summary>
/// "Show chapter titles  <  Title  >" in the Look card — the same cycle-row
/// pattern as Card animation, built at runtime (no scene edit). Three choices:
/// Off, Title (the default: a title at each chapter, then gone) and
/// Title + label (the title settles into a small label, top left, for the
/// whole chapter). Saved as <see cref="ChapterTitles.ShowPrefKey"/> (0 / 1, as
/// it always was) and <see cref="ChapterTitles.LabelPrefKey"/>; the recording
/// scene reads both when the script is parsed. Off renders a take exactly as
/// before the titles existed.
/// </summary>
public partial class MainMenuController
{
    Button   chapterTitlesPrevButton;
    TMP_Text chapterTitlesLabel;
    Button   chapterTitlesNextButton;

    void EnsureChapterTitleControls()
    {
        if (chapterTitlesLabel != null) return;
        BuildCycleControls("ChapterTitles", out chapterTitlesPrevButton, out chapterTitlesLabel, out chapterTitlesNextButton);
    }

    void WireChapterTitleRow()
    {
        if (chapterTitlesPrevButton != null) chapterTitlesPrevButton.onClick.AddListener(() => StepChapterTitles(-1));
        if (chapterTitlesNextButton != null) chapterTitlesNextButton.onClick.AddListener(() => StepChapterTitles(+1));
        UpdateChapterTitlesLabel();
    }

    void StepChapterTitles(int step)
    {
        ChapterTitles.CurrentMode = ChapterTitles.Step(ChapterTitles.CurrentMode, step);
        UpdateChapterTitlesLabel();
    }

    void UpdateChapterTitlesLabel()
    {
        if (chapterTitlesLabel != null) chapterTitlesLabel.text = ChapterTitles.ModeName(ChapterTitles.CurrentMode);
    }
}
