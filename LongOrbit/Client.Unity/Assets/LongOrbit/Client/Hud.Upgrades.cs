using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The Upgrades view on the Colonies tab (v0.29.1 "Hands on"): one row per built facility in
    /// every colony (orbital platforms included), then one per hauler, sorted by return per credit,
    /// each with its ladder and one buy button driven by the shared x1 / Next / Max chips. This file
    /// holds the members the scripted smoke run reads. The view itself is built by the HUD part of
    /// the release; until then the view reads as closed and empty.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>True while the Colonies tab is open on its Upgrades segment.</summary>
        public bool UpgradesViewShown { get { return false; } }

        /// <summary>The number of rows in the Upgrades view (facilities first, then haulers).</summary>
        public int UpgradeRowCount { get { return 0; } }

        /// <summary>
        /// The row at <paramref name="index"/> in display order: "f:{colonyId}:{slot}" for a facility,
        /// "h:{shipId}" for a hauler (invariant digits); null when out of range.
        /// </summary>
        public string UpgradeRowKey(int index) { return null; }

        /// <summary>Rows whose x1 upgrade is affordable now (the Colonies tab badge); 0 while the tab is staged-hidden.</summary>
        public int UpgradeBadgeCount { get { return 0; } }

        /// <summary>The ladder line of a facility card ("2 levels to TWIN DRILLS x2", "Top of the ladder"); null without a ladder.</summary>
        public string FacilityLadderText(int colonyId, int slot) { return null; }

        /// <summary>The ladder line of a hauler card; null without a ladder.</summary>
        public string HaulerLadderText(int shipId) { return null; }

        /// <summary>The bottom sheet's scroll offset; zero before the sheet exists. Setting it scrolls the sheet.</summary>
        public Vector2 SheetScrollOffset
        {
            get { return _sheetScroll != null ? _sheetScroll.scrollOffset : Vector2.zero; }
            set { if (_sheetScroll != null) _sheetScroll.scrollOffset = value; }
        }

        /// <summary>The first HUD element with this name, or null. Used by the scripted smoke run.</summary>
        public VisualElement Element(string name) { return _root != null ? _root.Q(name) : null; }
    }
}
