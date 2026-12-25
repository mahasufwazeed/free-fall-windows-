using System.Runtime.InteropServices;

namespace Freefall.Native;

// The parts of UIAutomationClient this app calls. Slots were checked against the
// type library in UIAutomationCore.dll; _VtblGap skips the ones not used.

[ComImport, Guid("ff48dba4-60ef-4201-aa87-54103eef594e")] class CUIAutomation;
[ComImport, Guid("e22ad333-b25f-460c-83d0-0581107395c9")] class CUIAutomation8;

[ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IUIAutomation
{
    [PreserveSig] int CompareElements(IUIAutomationElement a, IUIAutomationElement b, out int same); // 3
    void _VtblGap1_1();
    [PreserveSig] int GetRootElement(out IUIAutomationElement? e);                    // 5
    [PreserveSig] int ElementFromHandle(nint hwnd, out IUIAutomationElement? e);      // 6
    [PreserveSig] int ElementFromPoint(POINT p, out IUIAutomationElement? e);         // 7
    [PreserveSig] int GetFocusedElement(out IUIAutomationElement? e);                 // 8
    void _VtblGap2_1();
    [PreserveSig] int ElementFromHandleBuildCache(nint hwnd, IUIAutomationCacheRequest c, out IUIAutomationElement? e);  // 10
    [PreserveSig] int ElementFromPointBuildCache(POINT p, IUIAutomationCacheRequest c, out IUIAutomationElement? e);     // 11
    [PreserveSig] int GetFocusedElementBuildCache(IUIAutomationCacheRequest c, out IUIAutomationElement? e);             // 12
    void _VtblGap3_1();
    [PreserveSig] int get_ControlViewWalker(out IUIAutomationTreeWalker w);           // 14
    void _VtblGap4_3();
    [PreserveSig] int get_ControlViewCondition([MarshalAs(UnmanagedType.IUnknown)] out object c); // 18
    void _VtblGap5_1();
    [PreserveSig] int CreateCacheRequest(out IUIAutomationCacheRequest c);            // 20
    void _VtblGap6_2();
    [PreserveSig] int CreatePropertyCondition(int id, [MarshalAs(UnmanagedType.Struct)] object v, [MarshalAs(UnmanagedType.IUnknown)] out object c); // 23
}

[ComImport, Guid("34723aff-0c9d-49d0-9896-7ab52df8cd8a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IUIAutomation2
{
    void _VtblGap1_56();
    [PreserveSig] int put_AutoSetFocus(int on);          // 59
    void _VtblGap2_1();
    [PreserveSig] int put_ConnectionTimeout(uint ms);    // 61
    void _VtblGap3_1();
    [PreserveSig] int put_TransactionTimeout(uint ms);   // 63
}

[ComImport, Guid("b32a92b5-bc25-4078-9c08-d7ee95c48e03"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IUIAutomationCacheRequest
{
    [PreserveSig] int AddProperty(int id);               // 3
    [PreserveSig] int AddPattern(int id);                // 4
    void _VtblGap1_2();
    [PreserveSig] int put_TreeScope(int scope);          // 7
    void _VtblGap2_1();
    [PreserveSig] int put_TreeFilter([MarshalAs(UnmanagedType.IUnknown)] object c); // 9
}

[ComImport, Guid("14314595-b4bc-4055-95f2-58f2e42c9855"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IUIAutomationElementArray
{
    [PreserveSig] int get_Length(out int n);
    [PreserveSig] int GetElement(int i, out IUIAutomationElement e);
}

[ComImport, Guid("4042c624-389c-4afc-a630-9df854a541fc"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IUIAutomationTreeWalker
{
    void _VtblGap1_6();
    [PreserveSig] int GetParentElementBuildCache(IUIAutomationElement e, IUIAutomationCacheRequest c, out IUIAutomationElement? p); // 9
    [PreserveSig] int GetFirstChildElementBuildCache(IUIAutomationElement e, IUIAutomationCacheRequest c, out IUIAutomationElement? n); // 10
    void _VtblGap2_1();
    [PreserveSig] int GetNextSiblingElementBuildCache(IUIAutomationElement e, IUIAutomationCacheRequest c, out IUIAutomationElement? n); // 12
}

[ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IUIAutomationElement
{
    [PreserveSig] int SetFocus();                                                              // 3
    void _VtblGap1_4();                                                                        // 4-7
    [PreserveSig] int FindAllBuildCache(int scope, [MarshalAs(UnmanagedType.IUnknown)] object cond, IUIAutomationCacheRequest c, out IUIAutomationElementArray? found); // 8
    [PreserveSig] int BuildUpdatedCache(IUIAutomationCacheRequest c, out IUIAutomationElement? e); // 9
    void _VtblGap13_2();                                                                       // 10-11
    [PreserveSig] int GetCachedPropertyValue(int id, [MarshalAs(UnmanagedType.Struct)] out object v); // 12
    void _VtblGap2_3();                                                                        // 13-15
    [PreserveSig] int GetCurrentPattern(int id, [MarshalAs(UnmanagedType.IUnknown)] out object? p); // 16
    void _VtblGap3_2();                                                                        // 17-18
    [PreserveSig] int GetCachedChildren(out IUIAutomationElementArray? c);                     // 19
    void _VtblGap4_6();                                                                        // 20-25
    [PreserveSig] int get_CurrentHasKeyboardFocus(out int v);                                  // 26
    void _VtblGap5_8();                                                                        // 27-34
    [PreserveSig] int get_CurrentIsPassword(out int v);                                        // 35
    void _VtblGap6_16();                                                                       // 36-51
    [PreserveSig] int get_CachedProcessId(out int v);                                          // 52
    [PreserveSig] int get_CachedControlType(out int v);                                        // 53
    void _VtblGap7_1();                                                                        // 54
    [PreserveSig] int get_CachedName([MarshalAs(UnmanagedType.BStr)] out string? v);           // 55
    void _VtblGap8_2();                                                                        // 56-57
    [PreserveSig] int get_CachedHasKeyboardFocus(out int v);                                   // 58
    void _VtblGap9_1();                                                                        // 59
    [PreserveSig] int get_CachedIsEnabled(out int v);                                          // 60
    [PreserveSig] int get_CachedAutomationId([MarshalAs(UnmanagedType.BStr)] out string? v);   // 61
    [PreserveSig] int get_CachedClassName([MarshalAs(UnmanagedType.BStr)] out string? v);      // 62
    [PreserveSig] int get_CachedHelpText([MarshalAs(UnmanagedType.BStr)] out string? v);       // 63
    void _VtblGap10_3();                                                                       // 64-66
    [PreserveSig] int get_CachedIsPassword(out int v);                                         // 67
    [PreserveSig] int get_CachedNativeWindowHandle(out nint v);                                // 68
    void _VtblGap11_1();                                                                       // 69
    [PreserveSig] int get_CachedIsOffscreen(out int v);                                        // 70
    void _VtblGap12_4();                                                                       // 71-74
    [PreserveSig] int get_CachedBoundingRectangle(out RECT r);                                 // 75
}

[ComImport, Guid("fb377fbe-8ea6-46d5-9c73-6499642d3059"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IUIAutomationInvokePattern { [PreserveSig] int Invoke(); }
[ComImport, Guid("94cf8058-9b8d-4ab9-8bfd-4cd0a33c8c70"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IUIAutomationTogglePattern { [PreserveSig] int Toggle(); }
[ComImport, Guid("a8efa66a-0fda-421a-9194-38021f3578ea"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IUIAutomationSelectionItemPattern { [PreserveSig] int Select(); [PreserveSig] int AddToSelection(); [PreserveSig] int RemoveFromSelection(); [PreserveSig] int get_CurrentIsSelected(out int v); [PreserveSig] int get_CurrentSelectionContainer(out IUIAutomationElement? e); }
[ComImport, Guid("b488300f-d015-4f19-9c29-bb595e3645ef"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IUIAutomationScrollItemPattern { [PreserveSig] int ScrollIntoView(); }
[ComImport, Guid("6ba3d7a6-04cf-4f11-8793-a8d1cde9969f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IUIAutomationVirtualizedItemPattern { [PreserveSig] int Realize(); }
[ComImport, Guid("c690fdb2-27a8-423c-812d-429773c9084e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IUIAutomationItemContainerPattern { [PreserveSig] int FindItemByProperty(IUIAutomationElement? after, int property, [MarshalAs(UnmanagedType.Struct)] object value, out IUIAutomationElement? found); }
[ComImport, Guid("619be086-1f4e-4ee4-bafa-210128738730"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IUIAutomationExpandCollapsePattern { [PreserveSig] int Expand(); [PreserveSig] int Collapse(); [PreserveSig] int get_CurrentExpandCollapseState(out int s); }
[ComImport, Guid("a94cd8b1-0844-4cd6-9d2d-640537ab39e9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IUIAutomationValuePattern
{
    [PreserveSig] int SetValue([MarshalAs(UnmanagedType.BStr)] string v);
    [PreserveSig] int get_CurrentValue([MarshalAs(UnmanagedType.BStr)] out string? v);
    [PreserveSig] int get_CurrentIsReadOnly(out int v);
}
[ComImport, Guid("828055ad-355b-4435-86d5-3b51c14a9b1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IUIAutomationLegacyIAccessiblePattern
{
    void _VtblGap1_1();
    [PreserveSig] int DoDefaultAction();                                                            // 4
    void _VtblGap2_10();
    [PreserveSig] int get_CurrentDefaultAction([MarshalAs(UnmanagedType.BStr)] out string? v);      // 15
}
