using RhythmEngine.Core;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;

namespace osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Drawables.Objects.Presentation;

internal delegate void BmsLongNoteStateObserver(NoteSnapshot state, in BmsFrameContext frame);
