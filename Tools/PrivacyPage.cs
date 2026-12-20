using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>Whether apps may use the camera, the microphone and the PC's location. It only shows it: Windows takes a change
    /// to these from its own Settings and from nothing else, so each part has a button to its page there.</summary>
    internal sealed class PrivacyPage : PcPage
    {
        /// <summary>Where the answers come from. Tests put their own here.</summary>
        internal static IPrivacyStore Store { get; set; } = new WindowsPrivacy();

        private static readonly (PrivatePart Part, string Key, string Page)[] Parts =
        [
            (PrivatePart.Camera, "Str_Pc_Camera", "privacy-webcam"), (PrivatePart.Microphone, "Str_Pc_Microphone", "privacy-microphone"), (PrivatePart.Location, "Str_Pc_Location", "privacy-location"),
        ];

        private readonly Dictionary<PrivatePart, TextBlock[]> _answers = [];
        private readonly TextBlock _policy = Note("Str_Pc_Policy");

        internal PrivacyPage()
        {
            var all = new StackPanel();
            _policy.Margin = new Thickness(1, 0, 0, 8);
            _policy.Visibility = Visibility.Collapsed;
            all.Children.Add(_policy);
            foreach (var (part, key, page) in Parts)
            {
                var answers = _answers[part] = [Answer(part + ":Pc"), Answer(part + ":Apps"), Answer(part + ":DesktopApps")];
                all.Children.Add(Section(key, Row("Str_Pc_PrivacyPc", answers[0]), Row("Str_Pc_PrivacyApps", answers[1]), Row("Str_Pc_PrivacyDesktop", answers[2]),
                    Buttons(WindowsButton("Change:" + part, "Str_Pc_OpenWindows", page))));
            }
            Children.Add(all);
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
                var (state, answers) = (pair.Value, _answers[pair.Key]);
                // Off for the whole PC is off for every app, whatever the app's own answer is.
                bool apps = state.Pc && state.Apps;
                Say(answers[0], state.Pc);
                Say(answers[1], apps);
                Say(answers[2], apps && state.DesktopApps);
            }
        }

        private static void Say(TextBlock answer, bool on) => answer.Text = Loc(on ? "Str_Pc_On" : "Str_Motion_Off");

        private static TextBlock Answer(string id)
        {
            var answer = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
            answer.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            AutomationProperties.SetAutomationId(answer, "Privacy:" + id);
            return answer;
        }
    }
}
