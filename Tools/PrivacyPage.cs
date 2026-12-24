using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>Whether apps may use the camera, the microphone and the PC's location. It only shows it: Windows takes a change
    /// to these from its own Settings and from nothing else, so each part has a button to its page there.</summary>
    internal sealed class PrivacyPage : PcPage
    {
        /// <summary>Where the answers come from. Tests put their own here.</summary>
        internal static IPrivacyStore Store { get; set; } = new WindowsPrivacy();

        private static readonly (PrivatePart Part, int Glyph, string Key, string Page)[] Parts =
        [
            (PrivatePart.Camera, 0xE722, "Str_Pc_Camera", "privacy-webcam"), (PrivatePart.Microphone, 0xE720, "Str_Pc_Microphone", "privacy-microphone"),
            (PrivatePart.Location, 0xE819, "Str_Pc_Location", "privacy-location"),
        ];

        private readonly Dictionary<PrivatePart, PcRow> _rows = [];
        private readonly PcRow _policy = PolicyLine();

        internal PrivacyPage()
        {
            _policy.Visibility = Visibility.Collapsed;
            foreach (var (part, glyph, key, page) in Parts) _rows[part] = Named(new PcRow(glyph, "PrimaryBrush", WindowsButton("Change:" + part, key, 0xE8A7, page)), key);
            Children.Add(Stack(_policy, Card([.. _rows.Values])));
        }

        internal override string Id => "privacy";
        internal override string NameKey => "Str_Pc_Privacy";
        internal override int Glyph => 0xE72E;
        internal override string WindowsPage => "privacy";

        internal override void Refresh() => Run(() => true, () => Parts.ToDictionary(part => part.Part, part => Store.Read(part.Part)), Show);

        private void Show(Dictionary<PrivatePart, PrivacyState> states)
        {
            _policy.Visibility = Shown(states.Values.Any(state => state.Locked));
            foreach (var pair in states)
            {
                var (state, row) = (pair.Value, _rows[pair.Key]);
                // Off for the whole PC is off for every app, whatever the app's own answer is.
                bool apps = state.Pc && state.Apps;
                row.Lock(state.Locked);
                row.Under = string.Join(Environment.NewLine, Says("Str_Pc_PrivacyPc", state.Pc), Says("Str_Pc_PrivacyApps", apps), Says("Str_Pc_PrivacyDesktop", apps && state.DesktopApps));
            }
        }

        private static string Says(string key, bool on) => Loc(key) + ": " + Loc(on ? "Str_Pc_On" : "Str_Motion_Off");
    }
}
