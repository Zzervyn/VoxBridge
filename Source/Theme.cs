using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace VoxBridge
{
    internal sealed partial class Interface
    {
        bool light;
        string Green {get{return light?"#006955":"#65E3B7";}}
        string Purple {get{return light?"#5A37BA":"#C2A8FF";}}
        string Orange {get{return light?"#8D4B08":"#FFCB83";}}
        string Red {get{return light?"#A42647":"#FF98A7";}}
        string Neutral {get{return light?"#5D657F":"#939CB9";}}

        void BindTheme()
        {
            string path=Path.Combine(VoxBridge.Clients.Home,"theme.txt");
            light=live && Appearance.Read(path)=="light";
            ApplyPalette();
            Hook("ThemeBtn",delegate {
                CancelExit();
                Active("LanguageMenu",false);
                light=!light;
                ApplyPalette();
                TranslateWindow();
                if(live)
                {
                    try {Appearance.Save(path,light?"light":"dark");}
                    catch(Exception){Toast(L.Key("ThemeTemp"));}
                }
            });
        }

        void ThemeButton()
        {
            var button=Btn("ThemeBtn");
            string label=L.Text(light?"UseDark":"UseLight");
            button.ToolTip=label;
            AutomationProperties.SetName(button,label);
            Active("SunIcon",!light);
            Active("MoonIcon",light);
        }

        void ApplyPalette()
        {
            var resources=Window.Resources;
            Action<string,string,string> brush=(key,d,l)=>resources["Brush."+key]=Artwork.Ink(light?l:d);
            Action<string,string,string> color=(key,d,l)=>resources["Color."+key]=Artwork.ColorOf(light?l:d);
            brush("Canvas","#0E1017","#F5F6FB");
            brush("Text","#F3F4FB","#1C2036");
            brush("Hint","#9DA4B9","#5C647D");
            brush("Stroke","#2A2D3C","#DDE1EE");
            brush("Surface","#171923","#FFFFFF");
            brush("Button","#252837","#F8F9FD");
            brush("ButtonText","#EFF0FF","#282D45");
            brush("ButtonStroke","#3A3D50","#D1D6E6");
            brush("Hover","#19FFFFFF","#145033A9");
            brush("Primary","#B69BFF","#6245CF");
            brush("OnPrimary","#1B103A","#FFFFFF");
            brush("PrimaryStroke","#C6AFFF","#5A3EC6");
            brush("System","#ADB1C8","#5F6682");
            brush("Tab","#9EA3B9","#565E77");
            brush("ActiveTab","#C1ABFF","#5935BE");
            brush("SwitchOff","#3A3E50","#8791AC");
            brush("Knob","#E8EAFE","#FFFFFF");
            brush("KnobOn","#221833","#FFFFFF");
            brush("Frame","#303141","#D1D6E6");
            brush("Divider","#232635","#DDE1EE");
            brush("PickerIcon","#C3B1FC","#6245CF");
            brush("Chevron","#B8BBD0","#59617C");
            brush("HeroStroke","#3F375E","#D1C7F5");
            color("HeroStart","#1C1C30","#F3F0FF");
            color("HeroMiddle","#232040","#EBE7FF");
            color("HeroEnd","#28204E","#DFE9FF");
            brush("DefaultStatus","#AB92FD","#6B4AD4");
            brush("Badge","#BEA7FF","#5740B8");
            brush("Description","#BABAD1","#4D546F");
            brush("ActionIcon","#23173D","#FFFFFF");
            brush("Secondary","#302E48","#FFFFFFFF");
            brush("SecondaryStroke","#514B6C","#CBC4E8");
            brush("ExternalIcon","#D5D0EC","#5D5885");
            brush("HappIconSurface","#322B4E","#EFE9FF");
            brush("HappIcon","#D0BAFF","#6B45D5");
            brush("CardLabel","#CACEE0","#434B67");
            brush("Idle","#616680","#8088A1");
            brush("ProxyIconSurface","#193833","#DDF6F1");
            brush("ProxyIcon","#74DFCC","#087762");
            brush("DiscordIconSurface","#2A2F52","#E8EDFF");
            brush("DiscordIcon","#A7B3FF","#465BC1");
            brush("LocalSurface","#2A263F","#EFEAFF");
            brush("LocalLabel","#C7B4FF","#58419B");
            brush("Latency","#C1A7FF","#5936BF");
            brush("ScaleLabel","#858CA6","#656C84");
            brush("ChartCaption","#9197AF","#606982");
            brush("ChartDivider","#2B2E3D","#DDE1EE");
            brush("TestIdle","#646D89","#848CA3");
            brush("TestPending","#ADB4CC","#565D77");
            brush("DangerText","#FDA6B2","#A52544");
            brush("DangerSurface","#33212C","#FFF2F5");
            brush("DangerStroke","#58333E","#F2C6D0");
            brush("FooterLight","#A591E8","#6349B4");
            brush("WizardSurface","#211E39","#ECE8FF");
            brush("WizardStroke","#403860","#D1C8F6");
            brush("WizardBadge","#C3AAFF","#5833B3");
            brush("WizardDescription","#C6C4DB","#4A4E69");
            brush("WizardDot","#B49BE7","#6547C8");
            brush("WizardState","#E8E8F7","#30364E");
            brush("Menu","#202231","#FFFFFF");
            brush("MenuStroke","#464961","#C1C8DE");
            brush("Toast","#FA2A2D41","#FCFAF8FF");
            brush("ToastStroke","#565570","#C2B5EF");
            brush("Selected","#39324E","#EBE6FF");
            brush("LogText","#D3D7E8","#3F4760");
            brush("Focus","#FFFFFF","#211E45");
            Get<Image>("Wave").Source=Artwork.Waveform(light);
            Get<Image>("WelcomeWave").Source=Get<Image>("Wave").Source;
        }
    }
}
