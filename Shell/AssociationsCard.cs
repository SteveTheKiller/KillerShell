using System;
using System.Windows;

// The File associations tab in Settings (Controls/AppSettingsDialog.xaml, Shell/AppSettings.cs).
//
// The box's whole job is to be honest about a distinction Windows makes and most apps blur:
// REGISTERING puts KillerShell in the Open With list and in Settings' Default apps list, and we
// can do that. DEFAULTING is the user's call, made in Settings, and nothing here can or should
// do it for them. See Associations.cs.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        /// <summary>
        /// Fills the extension list and the status line, and decides which of the two action
        /// buttons make sense right now.
        /// </summary>
        private void SyncAssocCard()
        {
            if (_appSettings is not { } dlg) return;
            dlg.AssocStatus.Tag = AssocState();
            // One block per extension, so a line only ever breaks between two of them. As one string,
            // the narrow column broke ".properties" after its "p".
            dlg.AssocExtList.Children.Clear();
            foreach (string ext in App.TextExtensions)
            {
                var item = new System.Windows.Controls.TextBlock { Text = Services.BidiText.Isolate(ext), FontSize = 11, Margin = new Thickness(0, 0, 8, 0) };
                item.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextBrush");
                dlg.AssocExtList.Children.Add(item);
            }

            var (user, machine) = AssocState();

            // The all-users box is only meaningful from an elevated window, because HKLM is
            // not writable otherwise. Rather than let the click fail silently, say why.
            dlg.AssocAllUsers.IsEnabled = IsElevated;
            dlg.AssocAllUsers.IsChecked = machine;
            dlg.AssocAllUsers.ToolTip   = IsElevated ? null : Loc("Str_Assoc_NeedsAdmin");

            // One button that says what it will do: Register, or Unregister once either scope holds it, which is no main action.
            dlg.AssocRegisterBtn.Style = (System.Windows.Style)dlg.FindResource(user || machine ? "SettingsButton" : "SettingsMainButton");
            dlg.AssocRegisterBtn.SetResourceReference(System.Windows.Controls.ContentControl.ContentProperty,
                user || machine ? "Str_Assoc_Remove" : "Str_Assoc_Register");
            Controls.AppSettingsDialog.SetTabGlyph(dlg.AssocRegisterBtn, user || machine ? "\uE711" : "\uE710");
            MarkAssoc(dlg, user || machine ? "\uE73E" : "\uE946", user || machine ? "OkBrush" : "MutedTextBrush");

            dlg.AssocStatus.Text =
                machine ? Loc("Str_Assoc_StateMachine")
              : user    ? Loc("Str_Assoc_StateUser")
              :           Loc("Str_Assoc_StateNone");

            // A portable copy registering itself points every association at an exe the user
            // may well delete or move tomorrow. Not blocked - a portable copy on a stick is a
            // legitimate thing to want associations for - but it is worth saying out loud.
            if (App.IsPortable()) dlg.AssocStatus.Text += "\n" + Loc("Str_Assoc_Portable");
        }

        /// <summary>The mark before the status line, which says the same in words.</summary>
        internal static void MarkAssoc(Controls.AppSettingsDialog dlg, string glyph, string brush)
        {
            dlg.AssocMark.Text = glyph;
            dlg.AssocMark.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, brush);
        }

        /// <summary>Whether KillerShell is registered for this user, and for the whole PC.</summary>
        private static (bool User, bool Machine) AssocState()
            => (App.AssociationsRegistered(machine: false), App.AssociationsRegistered(machine: true));

        private void AssocToggle_Click(object sender, RoutedEventArgs e)
        {
            if (App.AssociationsRegistered(machine: false) || App.AssociationsRegistered(machine: true)) AssocRemove_Click(sender, e);
            else AssocRegister_Click(sender, e);
        }

        private void AssocRegister_Click(object sender, RoutedEventArgs e)
        {
            bool machine = _appSettings?.AssocAllUsers.IsChecked == true && IsElevated;
            bool ok = App.RegisterAssociations(machine);

            SyncAssocCard();
            if (!ok && _appSettings is { } dlg)
            {
                dlg.AssocStatus.Text = Loc("Str_Assoc_Failed");
                MarkAssoc(dlg, "\uE7BA", "MenuDangerBrush");
            }
            SetStatus(ok ? Loc("Str_Assoc_Registered") : Loc("Str_Assoc_Failed"));
        }

        private void AssocRemove_Click(object sender, RoutedEventArgs e)
        {
            // Both scopes, always. Registering per-user and later elevating to all-users
            // leaves two sets, and a Remove that only took one back would look like it failed.
            bool ok = App.UnregisterAssociations(machine: false);
            if (IsElevated) ok &= App.UnregisterAssociations(machine: true);

            SyncAssocCard();
            SetStatus(ok ? Loc("Str_Assoc_Removed") : Loc("Str_Assoc_Failed"));
        }

        /// <summary>
        /// Opens Settings on our own entry where Windows supports it, and on the plain Default
        /// apps page where it does not.
        /// </summary>
        /// <remarks>
        /// The registeredApp query parameter arrived in Windows 11 21H2 with the 2023-04
        /// cumulative update. On anything older the parameter is ignored rather than rejected,
        /// but the scope has to match where the app was actually registered - pointing at
        /// registeredAppUser when only HKLM has the key lands on an empty page.
        /// </remarks>
        private void AssocSettings_Click(object sender, RoutedEventArgs e)
        {
            string uri = "ms-settings:defaultapps";
            if (App.AssociationsRegistered(machine: true))
                uri += "?registeredAppMachine=" + Uri.EscapeDataString(App.AssocAppName);
            else if (App.AssociationsRegistered(machine: false))
                uri += "?registeredAppUser=" + Uri.EscapeDataString(App.AssocAppName);

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri)
                {
                    UseShellExecute = true,
                });
            }
            catch { SetStatus(Loc("Str_Assoc_Failed")); }
        }
    }
}
