using System.Runtime.InteropServices;
using Microsoft.Windows.Widgets.Providers;

namespace SpotifastWidget;

/// <summary>COM's class factory interface, which the board calls to get the provider.</summary>
[ComImport]
[ComVisible(false)]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("00000001-0000-0000-C000-000000000046")]
internal interface IClassFactory
{
    [PreserveSig]
    int CreateInstance(IntPtr pUnkOuter, ref Guid riid, out IntPtr ppvObject);

    [PreserveSig]
    int LockServer(bool fLock);
}

/// <summary>Hands out the one provider this process runs.</summary>
[ComVisible(true)]
internal sealed class ClassFactory(WidgetProvider provider) : IClassFactory
{
    private const int CLASS_E_NOAGGREGATION = unchecked((int)0x80040110);

    public int CreateInstance(IntPtr pUnkOuter, ref Guid riid, out IntPtr ppvObject)
    {
        ppvObject = IntPtr.Zero;
        if (pUnkOuter != IntPtr.Zero)
        {
            return CLASS_E_NOAGGREGATION;
        }
        IntPtr inspectable = WinRT.MarshalInspectable<IWidgetProvider>.FromManaged(provider);
        try
        {
            // Answers IUnknown, IInspectable and IWidgetProvider alike.
            return Marshal.QueryInterface(inspectable, ref riid, out ppvObject);
        }
        finally
        {
            Marshal.Release(inspectable);
        }
    }

    public int LockServer(bool fLock) => 0;
}

internal static class Native
{
    public const uint CLSCTX_LOCAL_SERVER = 0x4;
    public const uint REGCLS_MULTIPLEUSE = 0x1;

    [DllImport("ole32.dll")]
    public static extern int CoRegisterClassObject(
        [MarshalAs(UnmanagedType.LPStruct)] Guid rclsid,
        [MarshalAs(UnmanagedType.IUnknown)] object pUnk,
        uint dwClsContext,
        uint flags,
        out uint lpdwRegister);

    [DllImport("ole32.dll")]
    public static extern int CoRevokeClassObject(uint dwRegister);
}
