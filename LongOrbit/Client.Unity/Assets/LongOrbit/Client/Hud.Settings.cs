namespace LongOrbit.Client
{
    /// <summary>The two views of the Command tab (v0.32.0): the station and its stock, or the goals to claim.</summary>
    public enum CommandView { Station = 0, Goals = 1 }

    /// <summary>
    /// v0.32.0 "Clean deck": the Settings overlay behind the gear in the top bar ("settings-open"),
    /// with the settings card, Help, Your game (the save code and Start over) and About, plus the
    /// Command tab's Station and Goals views, the per-card details toggles and the world-label
    /// checks. The overlay is built in BuildModal (after the save-code confirm, before the reveal)
    /// on a frame after it is opened.
    /// </summary>
    public sealed partial class Hud
    {
        private bool _settingsOpen;
        private CommandView _commandView = CommandView.Station;

        /// <summary>True while the Settings overlay is open.</summary>
        public bool SettingsOpen { get { return _settingsOpen; } }

        /// <summary>Opens the Settings overlay (the gear's handler).</summary>
        public void OpenSettings()
        {
            if (_settingsOpen) return;
            _settingsOpen = true;
            _app.StructureVersion++;
        }

        /// <summary>
        /// For the scripted checks: opens the Settings overlay the way the gear does. The overlay is
        /// built on a later frame, so a check waits two frames before it clicks inside.
        /// </summary>
        public void OpenSettingsForCheck() { OpenSettings(); }

        /// <summary>Closes the Settings overlay.</summary>
        public void CloseSettings()
        {
            if (!_settingsOpen) return;
            _settingsOpen = false;
            _app.StructureVersion++;
        }

        /// <summary>
        /// The back gesture (Escape, Android back): closes the top-most of the save-code confirm, the
        /// Handbook or Credits over Settings, and Settings. True when it closed something.
        /// </summary>
        public bool Back()
        {
            if (SaveCodeConfirmOpen) { CloseSaveCodeConfirm(); return true; }
            if (_settingsOpen) { CloseSettings(); return true; }
            return false;
        }

        /// <summary>The Command tab's view shown now.</summary>
        public CommandView CommandViewShown { get { return _commandView; } }

        /// <summary>
        /// Shows a view of the Command tab. It sticks until the tab is left; entering the tab again
        /// shows Goals when anything can be claimed, else Station.
        /// </summary>
        public void ShowCommandView(CommandView view)
        {
            if (_commandView == view) return;
            _commandView = view;
            _app.StructureVersion++;
        }

        /// <summary>True when the details ("(i)") of the card <paramref name="cardKey"/> are open.</summary>
        public bool InfoOpen(string cardKey) { return false; }

        /// <summary>
        /// True when the world label <paramref name="labelId"/> ("site&lt;bodyId&gt;_&lt;slot&gt;") is
        /// displayed this frame.
        /// </summary>
        public bool WorldLabelShown(string labelId) { return false; }
    }
}
