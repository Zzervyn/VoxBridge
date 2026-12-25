using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace VoxBridge
{
    internal sealed partial class Interface
    {
        string toastMessage="";

        void BindLanguage()
        {
            var menu=Get<Border>("LanguageMenu");
            Hook("LanguageBtn",delegate {
                CancelExit();
                bool open=menu.Visibility!=Visibility.Visible;
                Active("LanguageMenu",open);
                if(open) Btn("Choose"+L.Code).Focus();
            });
            foreach(string code in L.Codes)
            {
                Hook("Choose"+code,delegate {
                    Active("LanguageMenu",false);
                    Btn("LanguageBtn").Focus();
                    if(L.Code==code) return;
                    L.Select(code);
                    TranslateWindow();
                    if(live)
                    {
                        try {L.SaveSelection();}
                        catch(Exception){Toast(L.Key("LanguageTemp"));}
                    }
                });
            }
            Window.PreviewMouseDown+=delegate {
                if(!menu.IsMouseOver && !Btn("LanguageBtn").IsMouseOver) Active("LanguageMenu",false);
            };
            Window.Deactivated+=delegate {Active("LanguageMenu",false);};
            Window.PreviewKeyDown+=(sender,e)=>{
                if(menu.Visibility!=Visibility.Visible) return;
                if(e.Key==Key.Escape)
                {
                    Active("LanguageMenu",false);
                    Btn("LanguageBtn").Focus();
                    e.Handled=true;
                }
                else if(e.Key==Key.Up || e.Key==Key.Down)
                {
                    var item=Keyboard.FocusedElement as Button;
                    int index=Array.FindIndex(L.Codes,c=>Btn("Choose"+c)==item);
                    if(index<0) return;
                    int n=L.Codes.Length;
                    Btn("Choose"+L.Codes[(index+(e.Key==Key.Up?-1:1)+n)%n]).Focus();
                    e.Handled=true;
                }
            };
            TranslateWindow();
        }

        void TranslateWindow()
        {
            Window.Language=XmlLanguage.GetLanguage(L.Culture.Name);
            foreach(var pair in L.Entries) Window.Resources["Loc."+pair.Key]=pair.Value;
            ThemeButton();
            Set("LanguageCode",L.Code.ToUpperInvariant());
            foreach(string code in L.Codes)
            {
                Active("Mark"+code,code==L.Code);
                Btn("Choose"+code).Background=code==L.Code?(Brush)Window.Resources["Brush.Selected"]:Brushes.Transparent;
            }
            Get<StackPanel>("LogItems").Children.Clear();
            for(int i=lines.Count-1;i>=0;i--)
                AddRow(lines[i].Stamp,lines[i].Message);
            Set("Session",L.Key("Session")+History.Duration(DateTime.Now-history.Since));
            Set("ToastText",toastMessage);
            if(started || view!=null || error.Length>0) Paint();
            else PaintTools();
        }

        Window CreateDialog(string title,string body)
        {
            var dialog=new Window {
                Title=L.Render(title),Icon=Window.Icon,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,
                ResizeMode=ResizeMode.NoResize,SizeToContent=SizeToContent.Height,Width=480,
                Language=Window.Language,Background=(Brush)Window.Resources["Brush.Surface"],Foreground=Window.Foreground,
                FontFamily=Window.FontFamily,FontSize=14
            };
            // The owned window has its own resource lookup scope.
            foreach(object key in Window.Resources.Keys)
                if(key is string && ((string)key).StartsWith("Brush.",StringComparison.Ordinal))
                    dialog.Resources[key]=Window.Resources[key];
            var box=new StackPanel{Margin=new Thickness(22)};
            box.Children.Add(new TextBlock{Text=L.Render(body),TextWrapping=TextWrapping.Wrap,LineHeight=21});
            var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
                Margin=new Thickness(0,22,0,0)};
            var cancel=new Button{Content=L.Text("Cancel"),Style=(Style)Window.Resources[typeof(Button)],IsCancel=true};
            var accept=new Button{Content=L.Text("Continue"),Style=(Style)Window.Resources["Primary"],Margin=new Thickness(10,0,0,0)};
            accept.Click+=delegate {dialog.DialogResult=true;};
            row.Children.Add(cancel);row.Children.Add(accept);box.Children.Add(row);
            dialog.Content=box;
            dialog.ContentRendered+=delegate {cancel.Focus();};
            return dialog;
        }

        bool Confirm(string title,string body)
        {
            CancelExit();
            var dialog=CreateDialog(title,body);
            dialog.Owner=Window;
            bool resume=timer.IsEnabled;
            timer.Stop();
            try {return dialog.ShowDialog()==true && !closing;}
            finally {if(resume && !closing) timer.Start();}
        }
    }
}
