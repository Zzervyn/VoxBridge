using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

namespace VoxBridge
{
    internal static partial class Checks
    {
        static void VerifyPackage()
        {
            var executable=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"VoxBridge.exe");
            var product=Assembly.LoadFrom(executable);
            Assert(product.GetName().Version.ToString(3)=="1.4.0","Release metadata");
            Assert(product.GetType("VoxBridge.Checks")==null && product.EntryPoint.DeclaringType.Name=="Program",
                "Release excludes test harness");
            var resources=product.GetManifestResourceNames();
            Assert(new[]{"Lang.ru","Lang.en","Lang.uk","Layout.xaml","VoxBridge.ico","Payload.DWrite.dll","Payload.force-proxy.dll"}
                .All(name=>resources.Contains(name)),"Standalone release resources");
            var app=new Application();
            var type=product.GetType("VoxBridge.Interface",true);
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
            // Do not call Start(). The non-live constructor leaves the host's profiles untouched.
            var ui=Activator.CreateInstance(type,flags,null,new object[]{false},null);
            var window=(Window)type.GetField("Window",flags).GetValue(ui);
            Action<string> click=name=>((Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            foreach(string code in new[]{"uk","ru","en"})
            {
                click("LanguageBtn");
                click("Choose"+code);
                click("ThemeBtn");
                var selected=(TextBlock)window.FindName("LanguageCode");
                var tab=(RadioButton)window.FindName("OptionsTab");
                var content=(FrameworkElement)window.Content;
                content.Measure(new Size(914,704));content.Arrange(new Rect(0,0,914,704));content.UpdateLayout();
                Assert(selected.Text==code.ToUpperInvariant() && (string)tab.Content==L.Load(code)["Settings"],
                    "Real executable UI and resource selection "+code);
            }
            window.Close();
            app.Shutdown();
        }
    }
}
