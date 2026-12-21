using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.32.0 "Clean deck": the save code rows of the Settings overlay's "Your game" card ("savecode-card":
    /// Copy save code, the code field with Paste, Load save code and the error line) and the confirm
    /// modal ("savecode-confirm") with the before and after summary.
    /// </summary>
    public sealed partial class Hud
    {
        private bool _saveCodeConfirmOpen;
        private string _saveCodeError = "";

        /// <summary>The save code held in the field ("set-savecode-field"); the scripted run sets it.</summary>
        public string SaveCodeField { get; set; } = "";

        /// <summary>True while the save-code confirm is on screen.</summary>
        public bool SaveCodeConfirmShown { get { return SaveCodeConfirmOpen; } }

        /// <summary>The error line under the field ("" when there is none).</summary>
        public string SaveCodeErrorText { get { return _saveCodeError; } }

        private bool SaveCodeConfirmOpen { get { return _saveCodeConfirmOpen; } }

        /// <summary>The save code rows, added once inside the overlay's "game-card", before Start over.</summary>
        private void SaveCodeRows(VisualElement parent)
        {
        }

        /// <summary>The save-code confirm, built from BuildModal while <see cref="SaveCodeConfirmOpen"/>.</summary>
        private void BuildSaveCodeConfirm()
        {
        }

        /// <summary>Closes the save-code confirm (its cancel button and the back gesture).</summary>
        private void CloseSaveCodeConfirm()
        {
            if (!_saveCodeConfirmOpen) return;
            _saveCodeConfirmOpen = false;
            _app.StructureVersion++;
        }
    }
}
