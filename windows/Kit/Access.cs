using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Bebrow.Kit;

// What screen readers and other assistive programs see: UI Automation, Windows' accessibility interface.
// Every element of a window is offered with its kind, name, state and place, and can be pressed from there.

[GeneratedComInterface, Guid("d6dd68d1-86fd-4332-8666-9abedea2d24c")]
partial interface ISimple
{
    [PreserveSig] int Options(out int o);
    [PreserveSig] int Pattern(int id, out nint provider);
    [PreserveSig] int Property(int id, out ComVariant value);
    [PreserveSig] int Host(out nint provider);
}

struct UiaRect { public double Left, Top, Width, Height; }

[GeneratedComInterface, Guid("f7063da8-8359-439c-9297-bbc5299a7d87")]
partial interface IFragment
{
    [PreserveSig] int Navigate(int direction, out nint fragment);
    [PreserveSig] int RuntimeId(out nint array);
    [PreserveSig] int Bounds(out UiaRect r);
    [PreserveSig] int Embedded(out nint array);
    [PreserveSig] int SetFocus();
    [PreserveSig] int FragmentRoot(out nint root);
}

[GeneratedComInterface, Guid("620ce2a5-ab8f-40a9-86cb-de3c75599b58")]
partial interface IFragmentRoot
{
    [PreserveSig] int FromPoint(double x, double y, out nint fragment);
    [PreserveSig] int Focused(out nint fragment);
}

[GeneratedComInterface, Guid("54fcb24b-e18e-47a2-b4d3-eccbe77599a2")]
partial interface IInvoke { [PreserveSig] int Invoke(); }

[GeneratedComInterface, Guid("56d00bd0-c4f4-433c-a836-1a52a57e0892")]
partial interface IToggle
{
    [PreserveSig] int Toggle();
    [PreserveSig] int State(out int s);
}

[GeneratedComInterface, Guid("fb8b03af-3bdf-48d4-bd36-1a65793be168")]
partial interface ISelection
{
    [PreserveSig] int Current(out nint array);
    [PreserveSig] int Several(out int yes);
    [PreserveSig] int Required(out int yes);
}

[GeneratedComInterface, Guid("2acad808-b2d4-452d-a407-91ff1ad167b2")]
partial interface ISelectionItem
{
    [PreserveSig] int Select();
    [PreserveSig] int AddTo();
    [PreserveSig] int RemoveFrom();
    [PreserveSig] int IsSelected(out int yes);
    [PreserveSig] int Container(out nint provider);
}

[GeneratedComInterface, Guid("d847d3a5-cab0-4a98-8c32-ecb45c59ad24")]
partial interface IExpand
{
    [PreserveSig] int Expand();
    [PreserveSig] int Collapse();
    [PreserveSig] int State(out int s);
}

[GeneratedComClass]
sealed unsafe partial class Provider(Surface surface, Element element) : ISimple, IFragment, IFragmentRoot, IInvoke, IToggle, ISelection, ISelectionItem, IExpand
{
    static readonly StrategyBasedComWrappers Wrappers = new();
    static readonly Guid SimpleId = typeof(ISimple).GUID, FragmentId = typeof(IFragment).GUID, RootId = typeof(IFragmentRoot).GUID;
    const int Gone = unchecked((int)0x80040201); // UIA_E_ELEMENTNOTAVAILABLE

    const string U = "uiautomationcore", O = "oleaut32";
    [LibraryImport(U)] private static partial nint UiaReturnRawElementProvider(nint h, nuint w, nint l, nint provider);
    [LibraryImport(U)] private static partial int UiaHostProviderFromHwnd(nint h, nint* provider);
    [LibraryImport(U)] private static partial int UiaRaiseAutomationEvent(nint provider, int id);
    [LibraryImport(U)] private static partial int UiaRaiseAutomationPropertyChangedEvent(nint provider, int id, ComVariant was, ComVariant now);
    [LibraryImport(U)] private static partial int UiaRaiseStructureChangedEvent(nint provider, int kind, int* id, int n);
    [LibraryImport(U)] private static partial int UiaRaiseNotificationEvent(nint provider, int kind, int processing, nint text, nint activity);
    [LibraryImport(U)] private static partial int UiaClientsAreListening();
    [LibraryImport(U)] private static partial int UiaDisconnectProvider(nint provider);
    [LibraryImport(O)] private static partial nint SafeArrayCreateVector(ushort type, int low, uint n);
    [LibraryImport(O)] private static partial int SafeArrayPutElement(nint array, int* at, void* value);

    readonly Surface _surface = surface;
    readonly Element _e = element;
    bool _dead;

    static Provider For(Surface s, Element e) => e.Access ??= new Provider(s, e);

    nint As(in Guid id)
    {
        var unknown = Wrappers.GetOrCreateComInterfaceForObject(this, CreateComInterfaceFlags.None);
        Marshal.QueryInterface(unknown, in id, out var p);
        Marshal.Release(unknown);
        return p;
    }

    public static nint Answer(Surface s, nuint w, nint l)
    {
        var p = For(s, s.Root).As(SimpleId);
        var r = UiaReturnRawElementProvider(s.Hwnd, w, l, p);
        Marshal.Release(p);
        return r;
    }

    static bool _loaded;
    static bool Listening
    {
        get
        {
            // Loading the library costs time, and nobody can be listening before a window was asked for its elements.
            _loaded = _loaded || Win.GetModuleHandleW("uiautomationcore.dll") != 0;
            return _loaded && UiaClientsAreListening() != 0;
        }
    }

    public static void Tell(Surface s, Element e, What what)
    {
        if (s.Hwnd == 0 || !Listening) return;
        var p = For(s, e).As(SimpleId);
        switch (what)
        {
            case What.Focus: UiaRaiseAutomationEvent(p, 20005); break;
            case What.Selected: UiaRaiseAutomationEvent(p, 20012); break;
            case What.Invoked: UiaRaiseAutomationEvent(p, 20009); break;
            case What.Toggle: UiaRaiseAutomationPropertyChangedEvent(p, 30086, default, ComVariant.Create(e.Checked == true ? 1 : 0)); break;
            case What.Expanded: UiaRaiseAutomationPropertyChangedEvent(p, 30070, default, ComVariant.Create(e.Expanded == true ? 1 : 0)); break;
            case What.Name:
                var v = ComVariant.Create(Marshal.StringToBSTR(e.Name) is var b ? Marshal.PtrToStringBSTR(b) : e.Name);
                UiaRaiseAutomationPropertyChangedEvent(p, 30005, default, v);
                v.Dispose();
                Marshal.FreeBSTR(b);
                break;
            case What.Structure: UiaRaiseStructureChangedEvent(p, 2, null, 0); break;
        }
        Marshal.Release(p);
    }

    public static void Announce(Surface s, string text)
    {
        if (s.Hwnd == 0 || !Listening) return;
        var p = For(s, s.Root).As(SimpleId);
        var t = Marshal.StringToBSTR(text);
        var a = Marshal.StringToBSTR("bebrow");
        try { UiaRaiseNotificationEvent(p, 4, 0, t, a); }
        catch (EntryPointNotFoundException) { } // older than Windows 10 1709
        Marshal.FreeBSTR(t);
        Marshal.FreeBSTR(a);
        Marshal.Release(p);
    }

    public void Disconnect()
    {
        _dead = true;
        if (!_loaded) return;
        var p = As(SimpleId);
        UiaDisconnectProvider(p);
        Marshal.Release(p);
    }

    bool Alive => !_dead && _surface.Hwnd != 0;
    bool IsRoot => _e == _surface.Root;

    /// <summary>Elements that only hold others are left out; their contents move up.</summary>
    static bool Shown(Element e) => e.Visible && !e.Box.Empty && e is not TextBox;
    static bool Plain(Element e) => e.Role == Role.Pane && e.Name.Length == 0;
    static IEnumerable<Element> KidsOf(Element e) => e.Kids.Where(Shown).SelectMany(k => Plain(k) ? KidsOf(k) : [k]);
    static Element? ParentOf(Element e)
    {
        var p = e.Parent;
        while (p is not null && p.Parent is not null && Plain(p)) p = p.Parent;
        return p;
    }

    nint Give(Element? e, in Guid id) => e is null ? 0 : For(_surface, e).As(id);

    // -- ISimple --------------------------------------------------------------------------------------------

    public int Options(out int o)
    {
        o = 1 | 0x20; // server side, and call on the thread of the window
        return 0;
    }

    bool Offers(int pattern) => pattern switch
    {
        10000 => _e.Role is Role.Button or Role.MenuItem or Role.Link or Role.ListItem && _e.Clicked is not null,
        10015 => _e.Role is Role.CheckBox || (_e.Role == Role.MenuItem && _e.Checked is not null),
        10001 => _e.Role is Role.TabList,
        10010 => _e.Role is Role.Tab or Role.Radio,
        10005 => _e.Expanded is not null,
        _ => false,
    };

    public int Pattern(int id, out nint provider)
    {
        provider = 0;
        if (!Alive) return Gone;
        if (!Offers(id)) return 0;
        provider = As(id switch
        {
            10000 => typeof(IInvoke).GUID, 10015 => typeof(IToggle).GUID, 10001 => typeof(ISelection).GUID, 10010 => typeof(ISelectionItem).GUID, _ => typeof(IExpand).GUID,
        });
        return 0;
    }

    public int Property(int id, out ComVariant value)
    {
        value = default;
        if (!Alive) return Gone;
        object? v = id switch
        {
            30003 => _e.Role switch
            {
                Role.Button => 50000, Role.Tab => 50019, Role.TabList => 50018, Role.Text or Role.Alert => 50020, Role.Menu => 50009, Role.MenuItem => 50011, Role.CheckBox => 50002,
                Role.Radio => 50013, Role.List => 50008, Role.ListItem => 50007, Role.Link => 50005, Role.ToolBar => 50021, Role.Group => 50026, _ => 50033,
            },
            30005 => _e.Name.Length > 0 ? _e.Name : IsRoot ? null : _e.Tip,
            30006 => _e.Keys.Length > 0 ? _e.Keys : null,
            30013 => _e.Status.Length > 0 ? _e.Status : _e is CheckBox { Note.Length: > 0 } c ? c.Note : null,
            30026 => _e.Status.Length > 0 ? _e.Status : null,
            30008 => _surface.FocusElement == _e && Win.GetFocus() == _surface.Hwnd,
            30009 => _e.Focusable,
            30010 => _e.Enabled,
            30011 => $"b{_e.Id}",
            30016 or 30017 => true,
            30022 => !_e.Showing,
            30152 => _e.Role is Role.Tab or Role.ListItem or Role.MenuItem ? KidsOf(ParentOf(_e)!).Where(k => k.Role == _e.Role).ToList().IndexOf(_e) + 1 : null,
            30153 => _e.Role is Role.Tab or Role.ListItem or Role.MenuItem ? KidsOf(ParentOf(_e)!).Count(k => k.Role == _e.Role) : null,
            _ => null,
        };
        value = v switch { int i => ComVariant.Create(i), bool b => ComVariant.Create(b), string s => ComVariant.Create(s), _ => default };
        return 0;
    }

    public int Host(out nint provider)
    {
        provider = 0;
        if (!Alive) return Gone;
        if (!IsRoot) return 0;
        nint p;
        var hr = UiaHostProviderFromHwnd(_surface.Hwnd, &p);
        provider = p;
        return hr;
    }

    // -- IFragment --------------------------------------------------------------------------------------------

    public int Navigate(int direction, out nint fragment)
    {
        fragment = 0;
        if (!Alive) return Gone;
        Element? to = null;
        if (direction is 3 or 4) to = direction == 3 ? KidsOf(_e).FirstOrDefault() : KidsOf(_e).LastOrDefault();
        else if (!IsRoot)
        {
            var parent = ParentOf(_e);
            if (direction == 0) to = parent;
            else if (parent is not null)
            {
                var all = KidsOf(parent).ToList();
                var i = all.IndexOf(_e) + (direction == 1 ? 1 : -1);
                if (i >= 0 && i < all.Count) to = all[i];
            }
        }
        fragment = Give(to, FragmentId);
        return 0;
    }

    public int RuntimeId(out nint array)
    {
        array = 0;
        if (IsRoot) return 0;
        array = SafeArrayCreateVector(3, 0, 2);
        int i = 0, v = 3; // UiaAppendRuntimeId
        SafeArrayPutElement(array, &i, &v);
        (i, v) = (1, _e.Id);
        SafeArrayPutElement(array, &i, &v);
        return 0;
    }

    public int Bounds(out UiaRect r)
    {
        r = default;
        if (!Alive) return Gone;
        var b = _surface.ToScreen(_e.Box);
        r = new() { Left = b.Left, Top = b.Top, Width = b.Width, Height = b.Height };
        return 0;
    }

    public int Embedded(out nint array)
    {
        array = 0;
        return 0;
    }

    public int SetFocus()
    {
        if (!Alive) return Gone;
        if (_e.Focusable) _surface.Focus(_e);
        return 0;
    }

    public int FragmentRoot(out nint root)
    {
        root = 0;
        if (!Alive) return Gone;
        root = Give(_surface.Root, RootId);
        return 0;
    }

    public int FromPoint(double x, double y, out nint fragment)
    {
        fragment = 0;
        if (!Alive) return Gone;
        var o = _surface.ToScreen(0, 0);
        var hit = _surface.Root.Find((int)x - o.X, (int)y - o.Y);
        while (hit is not null && hit.Parent is not null && Plain(hit)) hit = hit.Parent;
        fragment = Give(hit is TextBox ? null : hit ?? _surface.Root, FragmentId);
        return 0;
    }

    public int Focused(out nint fragment)
    {
        fragment = 0;
        if (!Alive) return Gone;
        fragment = Give(_surface.FocusElement is TextBox ? null : _surface.FocusElement, FragmentId);
        return 0;
    }

    // -- patterns ------------------------------------------------------------------------------------------------

    int Press()
    {
        if (!Alive) return Gone;
        if (!_e.Enabled) return unchecked((int)0x80040200); // UIA_E_ELEMENTNOTENABLED
        // Answer first, act after: what a press opens may keep this thread busy.
        Later.Run(_e.Click);
        return 0;
    }

    public int Invoke() => Press();
    public int Toggle() => Press();
    int IToggle.State(out int s) { s = _e.Checked == true ? 1 : 0; return 0; }
    public int Current(out nint array)
    {
        array = 0;
        if (!Alive) return Gone;
        var chosen = KidsOf(_e).FirstOrDefault(k => k.Selected);
        array = SafeArrayCreateVector(13, 0, chosen is null ? 0u : 1u);
        if (chosen is null) return 0;
        var p = Give(chosen, SimpleId);
        var i = 0;
        SafeArrayPutElement(array, &i, (void*)p);
        Marshal.Release(p);
        return 0;
    }
    public int Several(out int yes) { yes = 0; return 0; }
    public int Required(out int yes) { yes = 1; return 0; }
    public int Select() => Press();
    public int AddTo() => unchecked((int)0x80131509);
    public int RemoveFrom() => unchecked((int)0x80131509);
    public int IsSelected(out int yes) { yes = _e.Selected || _e.Checked == true ? 1 : 0; return 0; }
    public int Container(out nint provider) { provider = Give(ParentOf(_e), SimpleId); return 0; }
    public int Expand() => _e.Expanded == false ? Press() : 0;
    public int Collapse() => _e.Expanded == true ? Press() : 0;
    int IExpand.State(out int s) { s = _e.Expanded == true ? 1 : 0; return 0; }
}
