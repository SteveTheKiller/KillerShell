using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Models;
using KillerShell.Services;

namespace KillerShell.Controls
{
    /// <summary>
    /// A pane's tab as a screen reader finds it. The kit's TabSurfaceBorder is a Border, which screen readers never see, so
    /// this one says that it is a tab, what it is called, whether it is the open one and which of how many, and opens
    /// when the screen reader selects it. KillerNotes' NoteTabFace does the same for its notes.
    /// </summary>
    public sealed class PaneTabFace : TabSurfaceBorder
    {
        private SearchTab? _tab;
        private bool _wasActive;

        public PaneTabFace() => DataContextChanged += (_, _) =>
        {
            if (_tab != null) _tab.PropertyChanged -= Changed;
            _tab = DataContext as SearchTab;
            _wasActive = _tab?.IsActive == true;
            if (_tab != null) _tab.PropertyChanged += Changed;
        };

        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private void Changed(object? sender, PropertyChangedEventArgs e)
        {
            if (_tab == null) return;
            bool switched = _tab.IsActive != _wasActive;   // a tab also tells when it is set to what it was
            _wasActive = _tab.IsActive;
            if (UIElementAutomationPeer.FromElement(this) is not { } peer) return;
            if (e.PropertyName == nameof(SearchTab.Title)) peer.InvalidatePeer();
            if (!switched) return;
            peer.RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, !_tab.IsActive, _tab.IsActive);
            if (_tab.IsActive) peer.RaiseAutomationEvent(AutomationEvents.SelectionItemPatternOnElementSelected);
        }

        private T? Around<T>() where T : DependencyObject
        {
            DependencyObject? at = this;
            while (at is not (null or T)) at = VisualTreeHelper.GetParent(at) ?? LogicalTreeHelper.GetParent(at);
            return (T?)at;
        }

        private sealed class Peer : FrameworkElementAutomationPeer, ISelectionItemProvider
        {
            internal Peer(PaneTabFace face) : base(face) { }

            private PaneTabFace Face => (PaneTabFace)Owner;
            private ObservableCollection<SearchTab>? Tabs => Face.Around<PaneTabStrip>()?.ItemsSource as ObservableCollection<SearchTab>;

            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.TabItem;
            protected override string GetClassNameCore() => nameof(PaneTabFace);
            protected override string GetNameCore() => VisibleName.Escape(Face._tab?.Title);
            protected override bool IsControlElementCore() => Face.Around<PaneTabStrip>()?.IsShown == true;
            protected override bool IsContentElementCore() => IsControlElementCore();
            protected override int GetPositionInSetCore() => Face._tab is { } tab && Tabs is { } tabs ? tabs.IndexOf(tab) + 1 : base.GetPositionInSetCore();
            protected override int GetSizeOfSetCore() => Tabs?.Count ?? base.GetSizeOfSetCore();
            public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.SelectionItem ? this : base.GetPattern(pattern);

            public bool IsSelected => Face._tab?.IsActive == true;
            public IRawElementProviderSimple? SelectionContainer
                => Face.Around<PaneTabStrip>() is { } strip && FromElement(strip) is { } peer ? ProviderFromPeer(peer) : null;

            public void Select()
            {
                if (!IsEnabled()) throw new ElementNotEnabledException();
                if (Face._tab is { } tab && Face.Around<FilePane>() is { } pane) pane.Owner.SelectTab(pane, tab);
            }

            public void AddToSelection() => Select();
            public void RemoveFromSelection() { }   // one tab is always open
        }
    }

    /// <summary>The row of a pane's tabs, which a screen reader finds as their list.</summary>
    public sealed class PaneTabStrip : ItemsControl
    {
        /// <summary>False for a pane with a single tab, and for a pane that is put away.</summary>
        internal bool IsShown
        {
            get
            {
                for (DependencyObject? at = this; at != null; at = VisualTreeHelper.GetParent(at) ?? LogicalTreeHelper.GetParent(at))
                    if (at is UIElement { Visibility: not Visibility.Visible }) return false;
                return true;
            }
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer : FrameworkElementAutomationPeer, ISelectionProvider
        {
            internal Peer(PaneTabStrip strip) : base(strip) { }

            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Tab;
            protected override string GetClassNameCore() => nameof(PaneTabStrip);
            protected override bool IsControlElementCore() => ((PaneTabStrip)Owner).IsShown;
            protected override bool IsContentElementCore() => IsControlElementCore();
            // The open tab is drawn last, over its neighbors, and would be read last as well.
            protected override List<AutomationPeer>? GetChildrenCore() => base.GetChildrenCore()?.OrderBy(tab => tab.GetPositionInSet()).ToList();
            public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Selection ? this : base.GetPattern(pattern);

            public bool CanSelectMultiple => false;
            public bool IsSelectionRequired => true;
            public IRawElementProviderSimple[] GetSelection()
                => [.. (GetChildren() ?? []).Where(tab => tab is ISelectionItemProvider { IsSelected: true }).Select(ProviderFromPeer)];
        }
    }
}
