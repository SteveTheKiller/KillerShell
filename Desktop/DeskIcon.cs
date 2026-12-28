using System.ComponentModel;
using System.Windows.Media;
using KillerShell.Services;
using KillerShell.Shell;

namespace KillerShell.Desktop
{
    /// <summary>One icon as it is drawn. The same one stays for as long as its file does, so it keeps its selection while the
    /// folder is listed again.</summary>
    internal sealed class DeskIcon(DeskItem item) : INotifyPropertyChanged
    {
        private double _left, _top;
        private CloudState _cloud;
        private bool _aimed, _blank, _starting;

        public event PropertyChangedEventHandler? PropertyChanged;

        internal DeskItem Item { get; private set; } = item;
        internal string Key => Item.Key;
        internal bool IsFile => Item.Place == DeskPlace.None;

        /// <summary>The folder it stands for, which can be dropped on, or null.</summary>
        internal string? Folder => Item.IsDirectory && Item.Place is DeskPlace.None or DeskPlace.UserFolder ? Item.Path : null;

        public string Name => VisibleName.Escape(Item.Place switch
        {
            DeskPlace.None => Item.Name,
            DeskPlace.ThisPc => MainWindow.LocStatic("Str_Nav_ThisPc"),
            DeskPlace.UserFolder => System.IO.Path.GetFileName(Item.Path),
            DeskPlace.Network => MainWindow.LocStatic("Str_Perf_Network"),
            DeskPlace.RecycleBin => MainWindow.LocStatic("Str_Nav_RecycleBin"),
            _ => MainWindow.LocStatic("Str_Desk_ControlPanel"),
        });

        public string Tip => IsFile ? VisibleName.Escape(Item.Path) : Name;

        public string? ArtPath => _blank || Item.Place is DeskPlace.RecycleBin or DeskPlace.ControlPanel ? null : Item.Path;
        public bool IsDirectory => Item.IsDirectory;

        /// <summary>The picture of a place that has no path to ask by.</summary>
        public ImageSource? PlaceArt => Item.Place switch
        {
            DeskPlace.RecycleBin => IconCache.ForRecycleBin(Desks.IconSize),
            DeskPlace.ControlPanel => IconCache.ForProgram(SystemTools.ControlPanel, Desks.IconSize),
            _ => null,
        };

        public double Left { get => _left; set { if (_left != value) { _left = value; Tell(nameof(Left)); } } }
        public double Top { get => _top; set { if (_top != value) { _top = value; Tell(nameof(Top)); } } }

        /// <summary>True while something that can go into this folder is held over it.</summary>
        public bool IsAimed { get => _aimed; set { if (_aimed != value) { _aimed = value; Tell(nameof(IsAimed)); } } }

        /// <summary>It was opened and has no window yet (Starts.cs).</summary>
        public bool IsStarting { get => _starting; set { if (_starting != value) { _starting = value; Tell(nameof(IsStarting)); } } }

        public CloudState Cloud
        {
            get => _cloud;
            set
            {
                if (_cloud == value) return;
                _cloud = value;
                foreach (string name in new[] { nameof(Cloud), nameof(CloudGlyph), nameof(CloudLabel), nameof(IsOnlineOnly) }) Tell(name);
            }
        }

        public bool IsOnlineOnly => _cloud == CloudState.OnlineOnly;
        public string CloudGlyph => CloudFiles.GlyphOf(_cloud);
        public string CloudLabel => CloudFiles.LabelOf(_cloud);

        internal void Update(DeskItem item)
        {
            if (item == Item) return;
            Item = item;
            Tell(nameof(Name));
            Tell(nameof(Tip));
            Redraw();
        }

        /// <summary>Draws the picture again, for a file that has changed or a theme with its own.</summary>
        internal void Redraw()
        {
            // A path that has not changed is not drawn again, so it goes away for a moment.
            _blank = true;
            Tell(nameof(ArtPath));
            _blank = false;
            Tell(nameof(ArtPath));
            Tell(nameof(PlaceArt));
        }

        /// <summary>Says its words again, in a new language.</summary>
        internal void Reword() { Tell(nameof(Name)); Tell(nameof(Tip)); Tell(nameof(CloudLabel)); }

        private void Tell(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        /// <summary>The name a screen reader gives it.</summary>
        public override string ToString() => Name;
    }
}
