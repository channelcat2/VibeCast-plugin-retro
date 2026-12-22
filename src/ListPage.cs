using System.Windows;
using System.Windows.Controls;
using VibeCast.Core;

namespace VibeCast.Retro;

/// <summary>A page that is one list, with a sentence above it. Some lines lead to a list of their own, and Back returns from it.</summary>
internal abstract class ListPage : Screen
{
    private const int Step = 200;
    protected Retro Retro { get; }
    protected MenuList List { get; } = new(62, 25) { Width = 1200, Height = 690 };
    private readonly TextBlock _title = Ui.Label("", 50, bold: true), _help = Ui.Label("", 24, Ui.Dim, maxWidth: 1200);
    private readonly string _name;
    private readonly StackPanel _page;
    private int _from, _most = Step;
    protected bool Closed { get; private set; }
    /// <summary>The list that is open. Null is the first one.</summary>
    protected string? Place { get; private set; }

    protected ListPage(Retro retro, string name)
    {
        (Retro, _name) = (retro, name);
        Background = Ui.Background;
        _title.TextWrapping = TextWrapping.NoWrap;
        _help.MinHeight = 66;
        var all = _page = Ui.Stack(_title, _help.Margin(0, 8, 0, 22), List);
        (all.HorizontalAlignment, all.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        Children.Add(all);
        List.Chosen += i => i.Do();
        List.Highlighted += _ => Explain();
    }

    /// <summary>Puts something between the title and the list, which gets lower by its height.</summary>
    protected void Top(FrameworkElement what, double height) { _page.Children.Insert(1, what.Margin(0, 14, 0, 0)); List.Height -= height; }

    protected abstract IEnumerable<MenuItem> Items();
    /// <summary>What is said instead of what the line is for.</summary>
    protected virtual string? Said => null;
    protected virtual string NameOf(string place) => place;

    protected void Explain() => _help.Text = Said ?? List.Selected?.Help ?? "";

    protected void Fill(int? at = null)
    {
        if (Closed) return;
        _title.Text = Place is null ? _name : NameOf(Place);
        var all = Items().ToList();
        // A line is not much, but thousands of them are.
        if (all.Count > _most + 20) all = [.. all.Take(_most), new("Show more", () => { var i = List.Index; _most += Step; Fill(i); }, Then.Stay) { Icon = MenuIcons.Plus, Value = () => $"{all.Count - _most:N0} more" }];
        List.Fill(all, Math.Clamp(at ?? List.Index, 0, Math.Max(0, all.Count - 1)));
        Explain();
    }

    protected void Enter(string? place)
    {
        var back = place is null;
        if (!back && Place is null) _from = List.Index;
        (Place, _most) = (place, Step);
        Fill(back ? _from : 0);
    }

    /// <summary>One more step back than leaving the list. True when there was one.</summary>
    protected virtual bool OnBack() => false;

    public override void Close() => Closed = true;
    public override bool OnNav(Nav key)
    {
        if (key == Nav.Back) { if (OnBack()) return true; if (Place is null) return false; Enter(null); return true; }
        return List.OnNav(key) || key is Nav.Up or Nav.Down or Nav.Left or Nav.Right;
    }
}
