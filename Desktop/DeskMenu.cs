using System;
using System.Globalization;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerFamily.Controls;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Shell;

namespace KillerShell.Desktop
{
    /// <summary>The desktop's right-click cards: one for icons, one for the space between them.</summary>
    internal static class DeskMenu
    {
        private static string Text(string key) => MainWindow.LocStatic(key);

        internal static void Open(DeskWindow desk, DeskIcon? icon, DeskSpot? spot, bool keyboard)
            => CardBuilder.Open(icon == null ? ForSpace(desk, spot) : ForIcons(desk, icon), desk.CardTarget, keyboard, desk.PlaceOf(icon));

        internal static ContextMenu ForIcons(DeskWindow desk, DeskIcon icon)
        {
            var card = CardMenus.TileCard();
            var icons = Desks.Picked;
            string[] files = DeskCommands.Files(icons);
            bool one = icons.Count == 1, file = one && DeskCommands.OneFile(icons) != null, any = files.Length > 0;

            var picture = new Controls.PixelImage { Width = 32, Height = 32, Source = icon.IsFile || icon.PlaceArt == null ? IconCache.For(icon.Item.Path, 32, icon.IsDirectory) : icon.PlaceArt };
            string title = one ? icon.Name : string.Format(Text("Str_Status_Selected"), icons.Count.ToString("N0"));
            var header = CardMenus.Header(picture, title, one && icon.IsFile ? VisibleName.Escape(System.IO.Path.GetDirectoryName(icon.Item.Path)) : "");
            card.Items.Add(any ? CardMenus.HeaderSlot(card, header, Text("Str_Btn_Delete"), "Delete", After(desk, () => DeskCommands.Delete(desk, files, forever: false)))
                               : CardMenus.HeaderSlot(card, header));

            CardTile Act(string id, int glyph, string caption, string? shown, string? keys, Action run, bool enabled = true)
                => CardMenus.Tile(id, glyph, caption, shown, keys, After(desk, run), enabled);
            var open = Act("open", 0xE8E5, "Str_Btn_Open", null, "Enter", () => DeskCommands.Open(desk, icons));
            if (!any)
            {
                card.Items.Add(icon.Item.Place == DeskPlace.RecycleBin
                    ? CardMenus.Tiles(card, [open, Act("emptybin", 0xE74D, "Str_Menu_EmptyBin", null, null, () => DeskCommands.EmptyBin(desk))])
                    : CardMenus.Tiles(card, [open]));
                return card;
            }
            card.Items.Add(CardMenus.Tiles(card,
            [
                open,
                Act("edit", 0xE70F, "Str_Menu_Edit", "Str_Card_Edit", "F7", () => DeskCommands.Edit(icons), file),
                Act("openwith", 0xE7AC, "Str_Menu_OpenWith", null, "Ctrl+Shift+O", () => DeskCommands.OpenWith(desk, icons), file),
                Act("openadmin", 0xE7EF, "Str_Menu_OpenAdmin", null, "Ctrl+Shift+Enter", () => DeskCommands.OpenAsAdministrator(desk, icons), file),
                Act("cut", 0xE8C6, "Str_Menu_Cut", "Str_Card_Cut", "Ctrl+X", () => DeskCommands.Copy(desk, icons, cut: true)),
                Act("copy", 0xE8C8, "Str_Menu_Copy", "Str_Card_Copy", "Ctrl+C", () => DeskCommands.Copy(desk, icons, cut: false)),
                Act("copypath", 0xE8C8, "Str_Menu_CopyPath", null, "Ctrl+Shift+C", () => DeskCommands.CopyPath(desk, icons)),
                Act("rename", 0xE8AC, "Str_Menu_Rename", "Str_Card_Rename", "F2", () => DeskCommands.Rename(desk, icons)),
                Act("properties", 0xE946, "Str_Menu_Properties", null, "Alt+Enter", () => DeskCommands.Properties(desk, icons), one),
                Act("shellmenu", 0xE712, "Str_Menu_ShellMenu", null, "Shift+F10", () => DeskCommands.WindowsMenu(desk, icons)),
            ]));
            return card;
        }

        internal static ContextMenu ForSpace(DeskWindow desk, DeskSpot? spot)
        {
            var card = CardMenus.TileCard();
            CardTile Act(string id, int glyph, string caption, string? shown, string? keys, Action run, bool enabled = true)
                => CardMenus.Tile(id, glyph, caption, shown, keys, After(desk, run), enabled);

            var sorts = new[] { (DeskSort.Name, "Str_Col_Name"), (DeskSort.Type, "Str_Col_Type"), (DeskSort.Size, "Str_Col_Size"), (DeskSort.Date, "Str_Col_Modified") }
                .Select(s => Row(Capital(Text(s.Item2)), Desks.Sort == s.Item1, s.Item1, () => Desks.SortBy(s.Item1)));
            var sizes = Desks.Sizes.Zip(new[] { "Str_Desk_Small", "Str_Desk_Medium", "Str_Desk_Large" }, (size, key) => Row(Text(key), Desks.IconSize == size, size, () => Desks.Resize(size)));
            var last = MainWindow.Undoable.Next;
            card.Items.Add(CardMenus.Tiles(card,
            [
                CardMenus.Flyout("sort", ((char)0xE8CB).ToString(), Text("Str_FD_Sort"), null, sorts),
                CardMenus.Flyout("iconsize", ((char)0xE799).ToString(), Text("Str_Desk_IconSize"), null, sizes) with { Icon = "resize" },
                Act("paste", 0xE77F, "Str_Menu_Paste", "Str_Card_Paste", "Ctrl+V", () => DeskCommands.Paste(desk, spot), FileClipboard.HasFiles()),
                Act("newfolder", 0xE8F4, "Str_Menu_NewFolder", null, "Ctrl+Shift+N", () => DeskCommands.NewFolder(desk, spot)),
                MainWindow.NewTile(type => After(desk, () => DeskCommands.NewFile(desk, type, spot))(), After(desk, () => DeskCommands.NewShortcut(desk, spot))),   // NewMenu.cs
                // The same arrow as the file list's.
                Act("undo", 0xE7A7, last is { } kind ? MainWindow.UndoLabelKey(kind) : "Str_Card_Undo", null, "Ctrl+Z", () => DeskCommands.Undo(desk), last != null),
                .. MainWindow.Undoable.NextRedo is { } again ? new[] { Act("redo", 0xE7A6, MainWindow.UndoLabelKey(again, redo: true), null, "Ctrl+Y", () => DeskCommands.Undo(desk, redo: true)) } : [],
                Act("terminal", 0xE756, "Str_Menu_OpenTerminal", "Str_Card_Terminal", "F8", DeskCommands.OpenTerminal),
                Act("folder", 0xE838, "Str_Card_OpenFolder", null, null, () => DeskCommands.OpenFolder(Desks.Folders().Mine)),
                Act("background", 0xEB9F, "Str_Desk_Background", null, null, () => BarMenu.OpenPcSettings("background")),
                Act("display", 0xE7F4, "Str_Desk_Display", null, null, () => BarMenu.OpenPcSettings("display")),
            ]));
            return card;

            MenuItem Row(string label, bool on, object tag, Action run)
            {
                var row = CardMenus.FlyoutRow(label, null, null, (_, _) => After(desk, run)(), tag.ToString());
                row.IsChecked = on;
                return row;
            }
        }

        /// <summary>The column names are lowercase where they come from.</summary>
        private static string Capital(string word) => word.Length == 0 ? word : word.Substring(0, 1).ToUpper(CultureInfo.CurrentUICulture) + word.Substring(1);

        /// <summary>Once the card is gone, so that a dialog doesn't open behind it.</summary>
        private static Action After(DeskWindow desk, Action run) => () => desk.Dispatcher.BeginInvoke(DispatcherPriority.Background, run);
    }
}
