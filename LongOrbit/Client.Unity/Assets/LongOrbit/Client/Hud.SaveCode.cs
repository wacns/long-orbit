using System;
using System.Globalization;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.32.0 "Clean deck": the save code rows of the Settings overlay's "Your game" card ("savecode-card":
    /// Copy save code, the code field with Paste, Load save code and the error line) and the confirm
    /// modal ("savecode-confirm") with the before and after summary.
    ///
    /// The code itself lives in a string (<see cref="SaveCodeField"/>), never only in the widget: the
    /// HUD is rebuilt whenever StructureVersion moves (a job finishing does that), and a code can be
    /// 100 KB, so the one-line field shows a short form of a long code (its start and end) and the
    /// Load button reads the string. Copying and pasting use the system clipboard; a scripted run
    /// uses one in memory instead, so it never touches the clipboard of the machine it runs on.
    /// No account and no network: the code is the whole save, and nothing leaves the phone.
    /// </summary>
    public sealed partial class Hud
    {
        private bool _saveCodeConfirmOpen;
        private string _saveCodeError = "";
        private string _saveCodeField = "";
        /// <summary>What the field shows now (the code, or its short form), to tell the player's edits from our own.</summary>
        private string _saveCodeShown = "";
        /// <summary>The code the open confirm loads (the field may change under it) and the two summaries it shows.</summary>
        private string _saveCodePending;
        private SaveSummary _saveCodeNow, _saveCodeFromCode;
        private TextField _saveCodeInput;
        private VisualElement _saveCodeCard;
        private Label _saveCodeErrorLabel;
        private float _saveCodeCopiedUntil = -1f;
        /// <summary>The clipboard of a scripted run (SmokeMode): Copy writes here and Paste reads here.</summary>
        private string _smokeClipboard = "";

        /// <summary>Seconds the Copy button reads "Save code copied" after a copy (the toast waits until Settings closes).</summary>
        private const float SaveCodeCopiedSeconds = 2.5f;
        /// <summary>A code longer than this is shown in the field by its start and end only.</summary>
        private const int SaveCodeShownMax = 64;
        private const int SaveCodeShownHead = 26, SaveCodeShownTail = 10;
        /// <summary>Joins the start and end of a long code in the field: part of the code's short form, not text.</summary>
        private const string SaveCodeElision = "...";
        private const float SaveCodeTouch = 88f;

        /// <summary>
        /// The save code held in the field ("set-savecode-field"), in full. Setting it (Paste, typing,
        /// the scripted run) shows it in the field and clears the error line.
        /// </summary>
        public string SaveCodeField
        {
            get { return _saveCodeField; }
            set
            {
                _saveCodeField = value ?? "";
                ShowSaveCodeInField();
                ClearSaveCodeError();
            }
        }

        /// <summary>True while the save-code confirm is on screen.</summary>
        public bool SaveCodeConfirmShown { get { return SaveCodeConfirmOpen; } }

        /// <summary>The error line under the field ("" when there is none).</summary>
        public string SaveCodeErrorText { get { return _saveCodeError; } }

        private bool SaveCodeConfirmOpen { get { return _saveCodeConfirmOpen; } }

        // ------------------------------------------------------------------ the rows in Settings

        /// <summary>The save code rows, added once inside the overlay's "game-card", before Start over.</summary>
        private void SaveCodeRows(VisualElement parent)
        {
            var card = new VisualElement { name = "savecode-card" };
            card.AddToClassList("savecode-card");
            parent.Add(card);
            _saveCodeCard = card;
            Text(card, Strings.T("hud.savecode.title"), "body");
            Text(card, Strings.T("hud.savecode.info"), "sub");

            string copyText = Strings.T("hud.savecode.copy"), copiedText = Strings.T("hud.savecode.copied");
            var copy = Btn(card, "set-savecode-copy", copyText, "btn-small", CopySaveCode);
            copy.style.marginTop = 12;
            _live.Add(() =>
            {
                string want = Time.unscaledTime < _saveCodeCopiedUntil ? copiedText : copyText;
                if (copy.text != want) copy.text = want;
            });

            var row = Add(card, "row");
            row.style.marginTop = 12;
            _saveCodeInput = SaveCodeInput(row);
            var paste = Btn(row, "set-savecode-paste", Strings.T("hud.savecode.paste"), "btn-small", () => SaveCodeField = ReadClipboard());
            paste.style.marginLeft = 12;
            paste.style.flexShrink = 0;

            var load = Btn(card, "set-savecode-load", Strings.T("hud.savecode.load"), "btn-small", PreviewSaveCodePressed);
            load.style.marginTop = 12;

            _saveCodeErrorLabel = null;
            if (!string.IsNullOrEmpty(_saveCodeError)) AddSaveCodeErrorLabel();
        }

        /// <summary>The one-line code field: a hint while empty, at least a touch target high, the code's short form when it is long.</summary>
        private TextField SaveCodeInput(VisualElement row)
        {
            var field = new TextField { name = "set-savecode-field", multiline = false, maxLength = -1, isDelayed = false };
            field.AddToClassList("savecode-field");
            field.textEdition.placeholder = Strings.T("hud.savecode.field_hint");
            field.textEdition.hidePlaceholderOnFocus = true;
            field.style.flexGrow = 1;
            field.style.flexShrink = 1;
            field.style.minWidth = 0;
            field.style.minHeight = SaveCodeTouch;
            field.style.marginLeft = 0;
            field.style.marginRight = 0;
            // The default theme's field text is far too small at the 1080-wide reference: the same size as a button's.
            field.style.fontSize = 26;
            var input = field.Q(className: TextField.inputUssClassName);
            if (input != null)
            {
                input.style.flexGrow = 1;
                input.style.minHeight = SaveCodeTouch;
                input.style.fontSize = 26;
                input.style.unityTextAlign = TextAnchor.MiddleLeft;
            }
            HudFonts.ApplyBody(field);
            _saveCodeShown = SaveCodeShortForm(_saveCodeField);
            field.SetValueWithoutNotify(_saveCodeShown);
            field.RegisterValueChangedCallback(e => SaveCodeTyped(e.newValue));
            // A long code is shown in short: a tap selects it all, so a paste or typing replaces it whole.
            field.RegisterCallback<FocusInEvent>(e => { if (_saveCodeShown != _saveCodeField) field.SelectAll(); });
            row.Add(field);
            return field;
        }

        /// <summary>The player typed or pasted into the field: that is the code now (unless it is the short form we put there).</summary>
        private void SaveCodeTyped(string text)
        {
            if (text == _saveCodeShown) return;
            SaveCodeField = text;
        }

        /// <summary>Puts the held code (or its short form) in the field, without raising a change.</summary>
        private void ShowSaveCodeInField()
        {
            _saveCodeShown = SaveCodeShortForm(_saveCodeField);
            if (_saveCodeInput != null && _saveCodeInput.panel != null && _saveCodeInput.value != _saveCodeShown)
                _saveCodeInput.SetValueWithoutNotify(_saveCodeShown);
        }

        /// <summary>A code longer than SaveCodeShownMax as its start and end ("LO1:H4sIAAAA...0c5e9a1f"); a short one as it is.</summary>
        private static string SaveCodeShortForm(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            if (code.Length <= SaveCodeShownMax) return code;
            return code.Substring(0, SaveCodeShownHead) + SaveCodeElision + code.Substring(code.Length - SaveCodeShownTail);
        }

        private void CopySaveCode()
        {
            string code = _app.ExportSaveCode();
            if (string.IsNullOrEmpty(code))
            {
                ShowSaveCodeError(SaveCode.ErrorKey(SaveCodeError.Corrupt));
                AudioDirector.Fx(Sfx.Deny);
                return;
            }
            WriteClipboard(code);
            _saveCodeCopiedUntil = Time.unscaledTime + SaveCodeCopiedSeconds;
            // The toast waits while Settings is open: one is enough however often Copy is pressed.
            string copied = Strings.T("hud.savecode.copied");
            if (!_pendingToasts.Contains(copied)) Toast(copied);
        }

        /// <summary>Load save code: reads the held code; an error line when it cannot be loaded, else the confirm.</summary>
        private void PreviewSaveCodePressed()
        {
            SaveSummary now, fromCode;
            string errorKey;
            if (!_app.PreviewSaveCode(_saveCodeField, out now, out fromCode, out errorKey))
            {
                ShowSaveCodeError(errorKey);
                AudioDirector.Fx(Sfx.Deny);
                return;
            }
            _saveCodePending = _saveCodeField;
            _saveCodeNow = now;
            _saveCodeFromCode = fromCode;
            _saveCodeError = "";
            _saveCodeConfirmOpen = true;
            _app.StructureVersion++;
        }

        private void ShowSaveCodeError(string errorKey)
        {
            _saveCodeError = Strings.T(errorKey ?? SaveCode.ErrorKey(SaveCodeError.Corrupt));
            if (_saveCodeErrorLabel != null && _saveCodeErrorLabel.panel != null) _saveCodeErrorLabel.text = _saveCodeError;
            else if (_saveCodeCard != null && _saveCodeCard.panel != null) AddSaveCodeErrorLabel();
        }

        private void AddSaveCodeErrorLabel()
        {
            _saveCodeErrorLabel = Text(_saveCodeCard, _saveCodeError, "sub warn savecode-error");
            _saveCodeErrorLabel.name = "set-savecode-error";
            _saveCodeErrorLabel.style.marginTop = 8;
        }

        /// <summary>A new code in the field: the old error no longer applies (the line goes at once, without a rebuild).</summary>
        private void ClearSaveCodeError()
        {
            if (string.IsNullOrEmpty(_saveCodeError)) return;
            _saveCodeError = "";
            if (_saveCodeErrorLabel != null) _saveCodeErrorLabel.RemoveFromHierarchy();
            _saveCodeErrorLabel = null;
        }

        private void WriteClipboard(string text)
        {
            if (_app.SmokeMode) { _smokeClipboard = text ?? ""; return; }
            try { GUIUtility.systemCopyBuffer = text; }
            catch (Exception e) { Debug.LogWarning("[LongOrbit] could not copy to the clipboard: " + e.Message); }
        }

        private string ReadClipboard()
        {
            if (_app.SmokeMode) return _smokeClipboard;
            try { return GUIUtility.systemCopyBuffer ?? ""; }
            catch (Exception e)
            {
                Debug.LogWarning("[LongOrbit] could not read the clipboard: " + e.Message);
                return "";
            }
        }

        // ------------------------------------------------------------------ the confirm

        /// <summary>
        /// The save-code confirm, built from BuildModal while <see cref="SaveCodeConfirmOpen"/>: the
        /// question, the backup line, the game now beside the game in the code (credits, station
        /// level, colonies, systems, time since the start), then Load it and Keep my game.
        /// </summary>
        private void BuildSaveCodeConfirm()
        {
            var bg = Add(_modalHost, "modal-bg");
            PadSafe(bg, 0f);
            var modal = Add(bg, "modal");
            modal.name = "savecode-confirm";
            var content = ModalScroll(modal);
            Text(content, Strings.T("hud.savecode.confirm_title"), "h1");
            Text(content, Strings.T("hud.savecode.confirm_text"), "sub");

            var diff = Add(content, "inner savecode-diff");
            diff.name = "savecode-diff";
            diff.style.marginTop = 16;
            SaveCodeDiffRow(diff, "", Strings.T("hud.savecode.col_now"), Strings.T("hud.savecode.col_code"), true);
            var inv = CultureInfo.InvariantCulture;
            var a = _saveCodeNow;
            var b = _saveCodeFromCode;
            SaveCodeDiffRow(diff, Strings.T("hud.savecode.row_credits"), Format.Compact(a.Credits, Units.Credits), Format.Compact(b.Credits, Units.Credits), false);
            SaveCodeDiffRow(diff, Strings.T("hud.savecode.row_station"), a.StationLevel.ToString(inv), b.StationLevel.ToString(inv), false);
            SaveCodeDiffRow(diff, Strings.T("hud.savecode.row_colonies"), a.Colonies.ToString(inv), b.Colonies.ToString(inv), false);
            SaveCodeDiffRow(diff, Strings.T("hud.savecode.row_systems"), a.Systems.ToString(inv), b.Systems.ToString(inv), false);
            SaveCodeDiffRow(diff, Strings.T("hud.savecode.row_time"), Format.Duration(a.PlayMs), Format.Duration(b.PlayMs), false);

            var ok = Btn(modal, "savecode-confirm-ok", Strings.T("hud.savecode.confirm_ok"), "btn-primary", ConfirmLoadSaveCode);
            ok.style.marginTop = 16;
            var cancel = Btn(modal, "savecode-confirm-cancel", Strings.T("hud.savecode.confirm_cancel"), "btn-ghost", CloseSaveCodeConfirm);
            cancel.style.marginTop = 12;
        }

        /// <summary>A row of the confirm's table: what it is, then the value now and in the code, in two right-aligned columns.</summary>
        private static void SaveCodeDiffRow(VisualElement parent, string name, string now, string fromCode, bool header)
        {
            var row = Add(parent, "stat-row savecode-diff-row");
            row.style.alignItems = Align.Center;
            Text(row, name, "sub grow");
            string valueClass = header ? "sub savecode-col" : "body savecode-col";
            foreach (string value in new[] { now, fromCode })
            {
                var cell = Text(row, value, valueClass);
                // Fixed columns, so the figures line up under their headings at every text size.
                cell.style.width = Length.Percent(30);
                cell.style.flexShrink = 0;
                cell.style.unityTextAlign = TextAnchor.MiddleRight;
            }
        }

        /// <summary>Load it: replaces the game with the one in the code, or puts the reason on the error line.</summary>
        private void ConfirmLoadSaveCode()
        {
            string code = _saveCodePending ?? _saveCodeField;
            string errorKey;
            bool loaded = _app.LoadSaveCode(code, out errorKey);
            _saveCodeConfirmOpen = false;
            _saveCodePending = null;
            _overlayClosedAt = Time.unscaledTime;
            if (loaded)
            {
                _saveCodeField = "";
                _saveCodeShown = "";
                _saveCodeError = "";
                AudioDirector.Fx(Sfx.Confirm);
                Toast(Strings.T("hud.savecode.loaded"));
                CloseSettings();
            }
            else
            {
                // Back to Settings, where the error line shows why.
                _saveCodeError = Strings.T(errorKey ?? SaveCode.ErrorKey(SaveCodeError.Corrupt));
                AudioDirector.Fx(Sfx.Deny);
            }
            _app.StructureVersion++;
        }

        /// <summary>Closes the save-code confirm (its cancel button and the back gesture).</summary>
        private void CloseSaveCodeConfirm()
        {
            if (!_saveCodeConfirmOpen) return;
            _saveCodeConfirmOpen = false;
            _saveCodePending = null;
            _overlayClosedAt = Time.unscaledTime;
            _app.StructureVersion++;
        }
    }
}
