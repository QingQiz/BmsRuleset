# Skin System

[Back to README](../README.md) | [中文](./skin-system.zh-CN.md)

## Configuration Priority

For BMS 7K (seven keys plus scratch), skin configuration is selected in this order:

1. `[BMS]` with `Layout: 7K`
2. `[Mania]` with `Keys: 8` and `SpecialStyle: 1`
3. `[Mania]` with `Keys: 8`
4. `[Mania]` with `Keys: 7`
5. The ruleset's built-in fallback skin

## Creating a Skin

Place your images and a `skin.ini` in a folder, then import it as a normal osu! skin.

### skin.ini — `[BMS]` Section

Write one `[BMS]` section per layout you want to support. The `Layout:` key is required.

**Layout values:** `5K`, `7K`, `9K`, `10K`, `14K`, `18K`
(Aliases: `BMS5K`, `BME7K`, `PMS9K`, `BMS5KDouble`, `BME7KDouble`, `PMS9KDouble`)

### All Supported Keys

**Layout and positions:**

| Key              | Description                                 | Example |
|------------------|---------------------------------------------|---------|
| `Layout`         | Layout identifier (required)                | `7K`    |
| `HitPosition`    | Hit target Y from bottom (480-height space) | `440`   |
| `LightPosition`  | Column key-light Y                          | `440`   |
| `ScorePosition`  | Judgement popup Y                           | `250`   |
| `ComboPosition`  | Combo counter Y from top                    | `300`   |
| `JudgementLine`  | Show white line at hit position (`1`/`0`)   | `1`     |
| `KeysUnderNotes` | Draw key images under notes (`1`/`0`)       | `0`     |

**Column geometry:**

| Key                       | Description                                             | Example                   |
|---------------------------|---------------------------------------------------------|---------------------------|
| `ColumnWidth`             | Comma-separated widths for all N columns                | `45,45,45,45,45,45,45,45` |
| `ColumnLineWidth`         | Separator line widths — N+1 values                      | `0,1,1,1,1,1,1,1,0`       |
| `ColumnSpacing`           | Spacing between columns                                 | `2,2,2,2,2,2,2`           |
| `WidthForNoteHeightScale` | Reference width for note height scaling                 | `50`                      |
| `BarlineHeight`           | Bar line height multiplier (a line before each measure) | `1.2`                     |

> **Scratch column special notes**
>
> Column index 0 is **always** the scratch column, regardless of visual position.
>
> - `ColumnWidth` — the first value is always the scratch lane width
> - `NoteImage0` / `KeyImage0` — always refer to the scratch column
>
> With the **2P mod** (SecondPlayer), scratch moves to the rightmost visual position.
> Skin config applies automatically — no duplicate `[BMS]` section needed.
>
> For 5K (`s,1,2,3,4,5`):
>
> **ColumnLineWidth index remapping under 2P:**
>
> ```
> 1P visual order:   [s] [1] [2] [3] [4] [5]
> gap index:        0   1   2   3   4   5   6
>
> 2P visual order:   [1] [2] [3] [4] [5] [s]
> gap index:        0   2   3   4   5   1   6
> ```
>
> **ColumnSpacing index remapping under 2P:**
>
> ```
> 1P visual order: [s] [1] [2] [3] [4] [5]
> gap index:          1   2   3   4   5
>
> 2P visual order: [1] [2] [3] [4] [5] [s]
> gap index:          2   3   4   5   1
> ```

**Colors:**

| Key                           | Description                      | Example           |
|-------------------------------|----------------------------------|-------------------|
| `ColourColumnLine`            | Column separator color (R,G,B,A) | `255,255,255,50`  |
| `ColourJudgementLine`         | Hit target line color            | `255,255,255,255` |
| `ColourBarline`               | Measure bar line color           | `0,255,0,255`     |
| `ColourBreak`                 | Combo break flash color          | `255,0,0`         |
| `Colour1`–`ColourN`           | Per-column background color      | `0,0,0,0`         |
| `ColourLight1`–`ColourLightN` | Per-column key-light glow color  | `255,200,0`       |
| `Colour`                      | All-column background shorthand  | `0,0,0,0`         |
| `ColourLight`                 | All-column light shorthand       | `0,0,0`           |

**Fonts:**

| Key           | Description                                   | Default |
|---------------|-----------------------------------------------|---------|
| `ComboPrefix` | Texture prefix for combo counter digit images | `score` |

The combo counter uses `{ComboPrefix}-0.png` through `{ComboPrefix}-9.png` and stays hidden if the textures are missing.

**Note images:**

| Key                                           | Description                                    |
|-----------------------------------------------|------------------------------------------------|
| `NoteImage0`–`NoteImageN`                     | Per-column normal note image                   |
| `NoteImage0L`–`NoteImageNL` (or `NoteImageL`) | Per-column LN body image                       |
| `NoteImage0T`–`NoteImageNT` (or `NoteImageT`) | Per-column LN tail image                       |
| `NoteImage0H`–`NoteImageNH`                   | Per-column LN head (falls back to `NoteImage`) |
| `MineImage` / `MineImage0`–`MineImageN`       | Landmine image                                 |

**Key images:**

| Key                       | Description                  |
|---------------------------|------------------------------|
| `KeyImage0`–`KeyImageN`   | Per-column key (not pressed) |
| `KeyImage0D`–`KeyImageND` | Per-column key (pressed)     |

**Stage and effects:**

| Key                   | Description                                                    |
|-----------------------|----------------------------------------------------------------|
| `StageHint`           | Hit target image                                               |
| `StageLeft`           | Left stage border image                                        |
| `StageRight`          | Right stage border image                                       |
| `StageBottom`         | Bottom stage foreground image                                  |
| `StageLight`          | Column light/glow image (shown while key is held)              |
| `LightingN`           | Normal hit explosion image                                     |
| `LightingL`           | LN hit explosion image (also pulses during LN hold)            |
| `LightingNWidth`      | Normal explosion scale widths, comma-separated per column      |
| `LightingLWidth`      | LN explosion scale widths, comma-separated per column          |
| `LightFramePerSecond` | Column light animation FPS (alias: `StageLightFramePerSecond`) |

**Judgement images:**

| Key         | BMS judgement |
|-------------|---------------|
| `HitPGreat` | PGREAT        |
| `HitGreat`  | GREAT         |
| `HitGood`   | GOOD          |
| `HitBad`    | BAD           |
| `HitPoor`   | POOR / E-POOR |

### Frame Animations (N-suffix)

To provide a multi-frame animation, append `-0`, `-1`, `-2`, … to the texture name:

```
lightingN-0.png
lightingN-1.png
lightingN-2.png
```

`StageLight` uses the frame rate in `LightFramePerSecond`; `LightingN`/`LightingL` derive frame duration from the
frame count. A single file with no suffix, such as `lightingN.png`, displays as a static sprite.

This works for any image key: `NoteImage`, `KeyImage`/`KeyImageD`, `StageLight`, `LightingN`,
`LightingL`, `StageHint`, judgement images, etc.

### Missing image resources

Default image names apply only to omitted configuration keys. For a configured name, the ruleset searches the active
skin hierarchy for that exact resource. If it is missing everywhere, no image is drawn; the default name is not tried.

For example, an omitted `KeyImage1` uses `mania-key1` and may retrieve it from a fallback skin.
`KeyImage1: custom-key` with no `custom-key` resource renders an empty up-state instead of retrying
`mania-key1`.

Long-note tails fall back to heads, then normal notes; heads fall back to normal notes, as in osu!mania.
If the current skin cannot supply a judgement component, a lower-priority skin may supply the whole component.

### osu!mania Skin Compatibility

`[Mania]` sections are matched in this order:

- `[Mania]` with `SpecialStyle: 1` and scratch-inclusive keys (`6`, `8`, `12`, `16`)
- `[Mania]` with scratch-inclusive keys (`6`, `8`, `12`, `16`), before exact key-only fallback
- `[Mania]` with the exact key count

In `[Mania]` sections, use mania standard judgement names: `Hit300g` (PGREAT), `Hit300` (GREAT), `Hit200` (GOOD),
`Hit50` (BAD), `Hit0` (POOR).

## Stage editor

Open the osu! skin editor and select the BMS Stage component. The preview beatmap determines the layout. Stage-wide controls appear above the track, column boundary, judgement line, measure line, and border settings.

<p align="center">
  <img src="images/skin-component-stage.png" width="734" alt="Selected BMS Stage with resize handles, Stage-wide settings, and the track Size &amp; scale tab">
</p>

- **Keep total width** is on by default. Turn it off to let the Stage grow or shrink as you edit lane widths and gaps.
- Click a lane number, then choose **Size & scale** or **Images**. The file picker lists imported images and built-in artwork available to the preview. Select an animation by its first frame. Choose **Use skin default** to restore the original artwork.
- Click an adjacent pair to edit its gap and divider width. An N-lane preview has N−1 interior boundaries. **Separator colour** applies to all dividers in the current layout.
- **Revert to default** restores the skin’s original setting, including values from `skin.ini`.
- Use the copy button beside a setting to apply its value to all lanes, gaps, or dividers in the preview layout. Other settings stay unchanged.

Judgement-line, stage-border, and measure-line settings are independent of the selected lane. Changes are saved with the current skin layout.

<p align="center">
  <img src="images/skin-component-stage-settings.png" width="48%" alt="Column spacing, divider colour and width, judgement line and hit effect offsets, measure lines, and Stage border settings">
  <img src="images/skin-component-stage-images.png" width="48%" alt="Track Images tab showing all lane artwork slots, from lane background and notes to keys and hit effects">
</p>

## Skin Components

Open the **Skin Editor** during gameplay to add, remove, move, and resize components. Select a component to edit its
settings in the sidebar. Positions, sizes, and settings are saved in the active skin's BMS layout and restored when
that skin is used again. Chart files and `skin.ini` are unchanged.

Moving and resizing affect appearance only. Special resize rules are described below.

### Combo

Displays the combo using `ComboPrefix` digit textures (`score` by default). Digits animate on each increment and flash
with `ColourBreak` on a combo break. Missing digit textures hide the counter.

- **Auto-hide delay**: seconds before hiding after the last combo increment; each increment restarts the timer.
  Range: -1 to 100; default: 3; -1 disables automatic hiding.
- **Min visible combo**: minimum combo to display. Combos below it hide immediately. Range: 0 to 100; default: 10.

<p align="center">
  <img src="images/skin-component-combo.jpg" width="800" alt="Combo selected in the skin editor, with resize handles, auto-hide delay, and minimum visible combo settings">
</p>

### Judgement

Displays the latest judgement, replacing the previous result and restarting its animation. Text labels follow the
selected rules. The component uses `[BMS]` images `HitPGreat` through `HitPoor`, or their osu!mania equivalents
listed above. For [Malody](./judgements.md#malody), set custom images for BEST, COOL, GOOD, and MISS in the
PGREAT, GREAT, GOOD, and POOR slots, respectively. The default MISS image comes from `[BMS] HitPoor` or
`[Mania] Hit0` (osu!mania MISS).

- **Show E-POOR** toggles whether empty POOR judgements appear in the popup. It is enabled by default.

Select **Judgement Display** in the skin editor to choose a separate image for each grade from imported and
built-in skin images. Drag new images into the editor to add them to the current skin. Choose
**Default judgement image** to restore that grade’s skin-defined artwork and frame animation.

<p align="center">
  <img src="images/skin-component-judgement.jpg" width="800" alt="Judgement selected in the skin editor, with resize handles and the Show E-POOR setting">
</p>

### Conditional Display

Add `BmsConditionalDisplay` from the BMS toolbox in the skin editor. Choose a lane, judgement range, timing
and image for each independent display. For example, select Key 3, GREAT, At or below and fast to highlight
early hits graded GREAT or worse on the third key.

Still images appear for 200 ms. Select the first frame of a sequence such as `fast-0.png`, `fast-1.png` to
play it once at 60 FPS. Each trigger restarts playback. To alternate fast and slow images in the same position,
enable **Hide on the next non-matching judgement in the selected lane** on both displays.

### Hit Error Meter

Shows Fast on the left, Slow on the right, and 0 ms in the centre. Colours mark judgement windows; grey marks
E-POOR. The triangle shows average timing.

| Setting | Range / effect | Default |
|---------|----------------|---------|
| Judgement line thickness | 1–8 | 3 |
| Colour bar height | 0–20; 0 hides the coloured axis | 3 |
| Background opacity | 0%–100% | 60% |
| Judgement fade duration | 0.1–20 seconds | 10 seconds |
| Show E-POOR | E-POOR lines and grey regions | On |
| Show POOR | POOR lines at the visible colour bar's ends | On |
| Separate presses and releases | For charts with release judgement windows, show presses above hold releases on the same axis | Off |

Resize horizontally for axis length and vertically for judgement-line height. The initial width follows the timing
range; a width saved in the skin takes precedence.

<p align="center">
  <img src="images/skin-component-hit-error-meter.jpg" width="960" alt="Actual hit error meter settings beside real replay timing screenshots for BMS, OM and Malody, including OM split rows and E-POOR enabled">
</p>

### Replay Visualizer

Add `BmsReplayVisualizer` from the skin editor's BMS component toolbox to display note and input timing during
gameplay or replay playback.

Outlined shapes show notes and long notes. Filled rectangles span each key press to its release. Vertical dashed
lines connect matching note and input timings along each lane's horizontal centre. The fixed horizontal line marks
the current time: upcoming notes appear above it, while past notes and inputs move below it.

PGREAT, GREAT, GOOD, and BAD use their judgement colours. Missed notes (POOR) are red, E-POOR inputs are grey, and
notes or inputs without a corresponding judgement are white.

| Setting | Range / effect | Default |
|---------|----------------|---------|
| Show only in replays | Show the timeline only when watching a replay | Off |
| Visible time range (seconds) | 1–10 seconds across the component's height | 4 seconds |
| Show notes | Notes and their connections to key presses | On |
| Show key presses | Input rectangles and their connections to notes | On |
| Background opacity | 0%–100% | 65% |

Both screenshots show the same moment in a replay.

In the first image, the lanes from left to right show a PGREAT long note, PGREAT, GREAT, GOOD, BAD, a missed POOR,
E-POOR and an unjudged press, and a held PGREAT long note. White outlines show notes awaiting judgement.

| Notes and key presses | Key presses only (Show notes off) |
|-----------------------|----------------------------------|
| ![Replay visualizer with notes, inputs, timing connections, and all judgement colours](images/replay-visualizer-notes-and-inputs.png) | ![The same replay moment with only key presses and the current-time line visible](images/replay-visualizer-inputs-only.png) |

### Score Graph

Compares your current score with your personal best during play. The rules you select determine the score and
judgement labels: BMS rules use EX score, while [Malody](./judgements.md#malody) uses the 1,000,000-point scale.

- **Personal best**: the highest saved score with the same gameplay profile settings and compatible Mods. With a
  replay, the graph reconstructs the personal-best score progression and judgement counts.
- **Target**: for rules with score-based ranks, the graph also shows rank thresholds and the score needed for the
  next rank. The top rank remains the final target.

- **Current score colour** changes the live score bar and current-score accents.
- **Personal best colour** changes the personal-best bar, its final-score ghost, and personal-best accents.
- **Target colour** changes the target bar, its final-score ghost, and target accents.
- **Overall background colour** and **Overall background opacity** control the full component background.
- **Section background colour** and **Section background opacity** control the shared background of all sections.
  Both opacity settings are independent and do not affect bars or text.
- **Show score bars**, **Show score differences**, and **Show judgement comparison** toggle each section.
  At least one must stay visible.

The component enforces a minimum width and enough height for the visible sections.

<p align="center">
  <img src="images/skin-component-score-graph.jpg" width="350" alt="Tall score graph with default colours, live score bars, score differences, and judgement comparison">
  &emsp;
  <img src="images/skin-component-score-graph-colours.jpg" width="350" alt="Tall score graph with custom bar colours and more opaque section backgrounds">
</p>

### Health Bar

Fills from bottom to top. Assist Easy, Easy, and Normal show a clear line and change colour at the red-zone and clear
thresholds. The red zone ends at 20%; Assist Easy clears at 60%, Easy and Normal at 80%.

- **Groove low health colour** is used below the red-zone threshold.
- **Groove mid health colour** is used from the red-zone threshold up to the clear threshold.
- **Groove high health colour** is used at or above the clear threshold.
- **Hard**, **ExHard**, and **Hazard gauge fill colour** each set the single fill colour used by that survival gauge.

Class, ExClass, and ExHard Class use the Hard, ExHard, and Hazard fill colours respectively.

<p align="center">
  <img src="images/skin-component-health-bar.jpg" width="480" alt="Normal gauge at low, medium, and high health, followed by Hard, ExHard, and Hazard gauges">
</p>

### Song Progress

Shows playback progress with a glowing marker: it stays at the top during the intro, then moves downward during play.
The track sits at the Stage's left edge by default; its height determines the marker's travel distance.

**Indicator colour** changes the marker and its glow.

<p align="center">
  <img src="images/skin-component-song-progress.jpg" width="800" alt="Song Progress selected in the skin editor, with resize handles and the indicator colour setting">
</p>

### BGA

Displays the chart's base, layer 1, layer 2, and POOR BGA layers, including crop and opacity events. A judgement
that leaves combo at zero shows the POOR layer for 500 ms according to the chart's POOR BGA mode. This includes
BAD and POOR. E-POOR triggers it when combo is zero after the press: in 5K and PMS it resets combo, while in 7K it
keeps the existing combo. PMS's first BAD or E-POOR on a note follows the same rule. Each trigger restarts the duration.

The BGA scales to fit the component's rectangle while preserving its aspect ratio. It stays behind the playfield
and remains visible when the gameplay HUD is hidden.

- **Fill screen** expands the component across the full HUD area and is enabled in the default layout. Moving, resizing,
  or rotating the component automatically disables this option and preserves the edited BGA window.

**BGA dim** in the BMS settings applies to every component layout.

<p align="center">
  <img src="images/skin-component-bga.jpg" width="800" alt="BGA selected in the skin editor, with resize handles and the Fill screen setting">
</p>

### Stage

Contains the lanes, notes, measure lines, key area, judgement line, hit effects, and Stage artwork. They move together.

Stage edits are saved for the layout in the current gameplay preview. To edit another layout, preview it in the
skin editor first. Existing shared Stage settings are the starting point for layouts without custom settings.

**2P (right scratch)** follows the corresponding left-scratch Stage settings by default. To customise it separately,
enable the **2P** mod, open the gameplay preview, edit the Stage, and save the skin.

**Hide Scratch (HS)** uses the same Stage settings as the corresponding layout with scratch visible. The Stage
narrows around the same centre, and the remaining lanes keep their widths.

- **Judgement line offset** moves the line from its skin-defined position: positive moves up, negative moves down.
  The editor keeps it within the visible Stage. Judgement timing is unchanged.
- **Note height scale** scales the height of note heads and tails from 0.01x to 5x (default 1x). It does not move notes,
  alter long-note body length, or scale other Stage elements.

Stage resize handles have three functions:

- **Horizontal resize** (left/right handles) changes the Stage width, stretching lanes, notes, and Stage graphics
  horizontally without changing the visible lane length.
- **Vertical resize** (top/bottom handles) changes the visible lane length without vertically scaling notes or other
  Stage content.
- **Diagonal resize** (corner handles) scales the entire Stage uniformly, including lane width, note size, and Stage
  graphics, while preserving its proportions and the amount of lane content shown.

Stage is required and absent from the component toolbox. Deleting it resets the Stage position, size, and settings
for the current layout. For 2P, this restores inheritance from the left-scratch layout. If a saved layout has duplicates,
only the first is kept.

### Text

Shows a dark-backed banner for `Game Start`, channel `99` messages from `#TEXTxx`, and `#TEXT00` on POOR when defined.
Scroll-speed changes show the new multiplier with `>>` or `<<`. Messages fade after a short delay.

This component has no sidebar settings. The editor shows `Sample Text Event` for positioning and scaling because
the banner is transparent between messages. The placeholder does not appear during gameplay.

<p align="center">
  <img src="images/skin-component-text.jpg" width="480" alt="Game Start text banner">
</p>

<p align="center">
  <img src="images/skin-component-text-speed-up.jpg" width="480" alt="Yellow acceleration banner showing right arrows and 1.5x">
</p>

<p align="center">
  <img src="images/skin-component-text-speed-down.jpg" width="480" alt="Blue deceleration banner showing left arrows and 0.5x">
</p>

## Example skin.ini (7K)

```ini
[General]
Name : My BMS Skin
Author : yourname

[BMS]
Layout : 7K

HitPosition : 440
LightPosition : 440
ScorePosition : 250
JudgementLine : 1
KeysUnderNotes : 0

LightFramePerSecond : 40
ColumnWidth : 45,45,45,45,45,45,45,45
WidthForNoteHeightScale : 50
BarlineHeight : 1.2

ColourBarline : 0,255,0,255
ColourColumnLine : 255,255,255,50
ColourJudgementLine : 255,255,255,255
ColumnLineWidth : 0,1,1,1,1,1,1,1,0

Colour : 0,0,0,0
ColourLight : 0,0,0

; BMS 7K column order: scratch even odd even center even odd even
NoteImage0 : note-scratch
NoteImage1 : note-even
NoteImage2 : note-odd
NoteImage3 : note-even
NoteImage4 : note-center
NoteImage5 : note-even
NoteImage6 : note-odd
NoteImage7 : note-even

NoteImageL : note-ln-body
NoteImageT : note-ln-tail
MineImage : note-mine

KeyImage0 : mania-keyS
KeyImage0D : mania-keySD
KeyImage1 : mania-key1
KeyImage1D : mania-key1D
KeyImage2 : mania-key2
KeyImage2D : mania-key2D
KeyImage3 : mania-key1
KeyImage3D : mania-key1D
KeyImage4 : mania-key2
KeyImage4D : mania-key2D
KeyImage5 : mania-key1
KeyImage5D : mania-key1D
KeyImage6 : mania-key2
KeyImage6D : mania-key2D
KeyImage7 : mania-key1
KeyImage7D : mania-key1D

StageHint : mania-stage-hint
StageLeft : stage-left
StageRight : stage-right
StageBottom : stage-bottom
StageLight : stage-light
LightingN : lightingN
LightingL : lightingL
LightingNWidth : 50,50,50,50,50,50,50,50
LightingLWidth : 50,50,50,50,50,50,50,50

HitPGreat : j-pgreat
HitGreat : j-great
HitGood : j-good
HitBad : j-bad
HitPoor : j-poor
```

The full built-in skin (covering all 6 layouts) is at
`Ruleset/osu.Game.Rulesets.BmsRuleset/Resources/Skins/Modern/skin.ini` — use it as a reference.
