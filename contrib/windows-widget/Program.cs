// The Widgets board starts this process with -RegisterProcessAsComServer and
// asks for the provider class named in Package.appxmanifest. The process
// stays while the board holds widgets and leaves when the last one is removed.

using System.Runtime.InteropServices;
using SpotifastWidget;

// Opened by hand there is nothing to show: the widget lives on the board.
if (!args.Contains("-RegisterProcessAsComServer"))
{
    return;
}

WinRT.ComWrappersSupport.InitializeComWrappers();

var provider = new WidgetProvider();
var factory = new ClassFactory(provider);
int hr = Native.CoRegisterClassObject(
    WidgetProvider.ClassId,
    factory,
    Native.CLSCTX_LOCAL_SERVER,
    Native.REGCLS_MULTIPLEUSE,
    out uint cookie);
Marshal.ThrowExceptionForHR(hr);

provider.WaitUntilEmpty();

Native.CoRevokeClassObject(cookie);
provider.Dispose();
