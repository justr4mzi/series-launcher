using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace LeonidaLauncher;

internal static class MusicApps
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern int GetPackagesByPackageFamily(string family,ref uint count,IntPtr names,ref uint length,IntPtr buffer);
    private static bool Package(string family)
    {
        uint count=0,length=0;
        GetPackagesByPackageFamily(family,ref count,IntPtr.Zero,ref length,IntPtr.Zero);
        return count>0;
    }
    internal static bool Installed(string service) => Detect(service,
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Package);
    internal static bool Detect(string service,string local,string roaming,Func<string,bool> package)
    {
        bool Has(string root,string relative)=>root.Length!=0 && File.Exists(Path.Combine(root,relative));
        return service switch {
            "spotify"=>Has(local,@"Programs\Spotifast\spotifast.exe") || Has(local,@"Microsoft\WindowsApps\Spotify.exe") ||
                Has(roaming,@"Spotify\Spotify.exe") || package("SpotifyAB.SpotifyMusic_zpdnekdrzrea0"),
            "apple"=>package("AppleInc.AppleMusicWin_nzyj5cx40ttqa"),
            "deezer"=>Has(local,@"Programs\deezer-desktop\Deezer.exe") || package("Deezer.62021768415AF_q7m17pa7q8kj0"),
            _=>false };
    }
}

public partial class MainWindow
{
    private void ShowRadio(Func<string,bool> installed)
    {
        SettingRows.Children.Clear();
        TextBlock Text(string text,double size=14,bool bold=false) => new() {Text=text,FontSize=size,
            FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal, TextWrapping=TextWrapping.Wrap,
            Foreground=bold?Brushes.White:Brushes.MistyRose};
        SettingRows.Children.Add(Text("Ta musique dans la voiture",20,true));
        var intro=Text("Choisis l'appli que tu utilises. Elle s'ouvrira toute seule avec le jeu.");
        intro.Margin=new Thickness(0,4,0,9);
        SettingRows.Children.Add(intro);
        var warning=Text("Choisir une appli désactivera VI Emotes.",13,true);
        warning.Visibility=saved.ViEmotesEnabled?Visibility.Visible:Visibility.Collapsed;
        SettingRows.Children.Add(warning);
        var cards=new UniformGrid {Rows=2,Columns=2,Margin=new Thickness(-3,2,-3,8)};
        SettingRows.Children.Add(cards);
        var summary=Text("");
        AutomationProperties.SetLiveSetting(summary,AutomationLiveSetting.Polite);
        SettingRows.Children.Add(summary);
        var services=MoreButton.ContextMenu.Items.OfType<MenuItem>().Single(i=>i.Tag is "MusicRadio").Items.OfType<MenuItem>();
        foreach(var (id,name) in new[]{
            ("spotify","Spotify"),("apple","Apple Music"),
            ("deezer","Deezer"),("","Pas de radio")})
        {
            bool present=id!="" && installed(id);
            var service=services.Single(i=>(string)i.Tag==id);
            string availability=present?"Installée":"Pas installée";
            var content=new DockPanel {VerticalAlignment=VerticalAlignment.Center};
            var icon=(Viewbox)FindResource("Music."+(id==""?"off":id));
            icon.Width=icon.Height=36;
            icon.Margin=new Thickness(0,0,10,0);
            content.Children.Add(icon);
            var labels=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            content.Children.Add(labels);
            labels.Children.Add(Text(name,16,true));
            if(id=="spotify") labels.Children.Add(Text("Spotify ou Spotifast",12));
            if(id!="") {
                var badge=Text(availability,13);
                if(present)badge.Foreground=Brushes.PaleGreen;
                labels.Children.Add(badge);
            }
            var card=new RadioButton {Style=(Style)FindResource("MusicCard"),Tag=id,GroupName="CarMusic",
                Content=content,IsChecked=saved.MusicRadio==id,MinHeight=84};
            AutomationProperties.SetName(card,id==""?name:$"{name}, {(id=="spotify"?"Spotify ou Spotifast, ":"")}{availability}");
            void Describe()
            {
                summary.Text=id==""?"Radio désactivée.":!present?$"Installe d'abord {name} et connecte-toi, puis relance le jeu.":
                    $"Radio activée avec {name}. En voiture, appuie sur la croix gauche de la manette pour l'ouvrir.";
                warning.Visibility=saved.ViEmotesEnabled?Visibility.Visible:Visibility.Collapsed;
            }
            if(card.IsChecked==true) Describe();
            card.Checked+=(_,e)=>{
                SelectRadio(service,e);
                if(saved.MusicRadio!=id) {ShowRadio(installed);return;}
                Describe();
                Status.Text="";
            };
            cards.Children.Add(card);
        }
    }
}
