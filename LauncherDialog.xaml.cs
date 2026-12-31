using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace LeonidaLauncher;

public partial class LauncherDialog : Window
{
    private bool accepted;
    private Func<bool>? allowed;
    private LauncherDialog(string title,string text,string yes,string? no,bool defaultYes)
    {
        InitializeComponent();
        Title=Heading.Text=title;
        Message.Text=text;
        Accept.Content=yes;
        Secondary.Content=no;
        Secondary.Visibility=no==null?Visibility.Collapsed:Visibility.Visible;
        Accept.IsDefault=defaultYes;
        Secondary.IsDefault=!defaultYes;
        Accept.Click+=(_,_)=>{
            if(allowed?.Invoke()==false) {RefreshGuard();return;}
            accepted=true;
            Close();
        };
        Secondary.Click+=(_,_)=>Close();
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){e.Handled=true; Close();}
            else if(e.Key==Key.Enter){
                e.Handled=true;
                var button=Secondary.IsKeyboardFocused || (!Accept.IsKeyboardFocused && Secondary.IsDefault)?Secondary:Accept;
                if(button.IsEnabled)button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            }
        };
        Loaded+=(_,_)=>{if(defaultYes && Accept.IsEnabled)Accept.Focus();else Secondary.Focus();};
    }

    internal static LauncherDialog Memory(bool restart,bool removal,bool hasRight,bool enoughRam)
    {
        if(restart) return new("Redémarrage du PC nécessaire",
            removal?"Redémarre ton PC pour terminer le retrait du droit mémoire.":
                    "C'est presque prêt. Redémarre ton PC pour que l'option prenne effet.",
            "Redémarrer maintenant","Plus tard",false);
        var dialog=new LauncherDialog("Améliorer les performances",
            (enoughRam?"Ton PC a au moins 32 Go de RAM. ":"")+
            "Le jeu peut utiliser des pages mémoire plus grandes, ce qui peut améliorer les performances."+
            (hasRight?" Ton compte a déjà l’autorisation. Aucun redémarrage nécessaire.":""),
            "Activer","Plus tard",false);
        dialog.Instructions.Visibility=hasRight?Visibility.Collapsed:Visibility.Visible;
        return dialog;
    }

    internal static LauncherDialog SecurityNotice() => new("🛡  Sécurité des mods",
        "Windows peut bloquer un mod qu’il juge dangereux. Consulte l’historique de protection pour connaître le fichier concerné. N’installe que des mods de confiance.\n\nLes textures KZIOX utilisent VISE. Le module kz-texfix.asi signalé par Defender n’est pas fourni. Le lanceur ne modifie pas ta protection.",
        "Ouvrir Sécurité Windows","Non merci",false);

    private void RefreshGuard()
    {
        Accept.IsEnabled=allowed?.Invoke()!=false;
        Blocked.Visibility=Accept.IsEnabled?Visibility.Collapsed:Visibility.Visible;
    }
    internal bool Ask(Window? owner,Func<bool>? guard=null)
    {
        if(owner is {IsVisible:true}) { Owner=owner; WindowStartupLocation=WindowStartupLocation.CenterOwner; ShowInTaskbar=false; }
        allowed=guard;
        RefreshGuard();
        var timer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(1)};
        timer.Tick+=(_,_)=>RefreshGuard();
        if(guard!=null) timer.Start();
        try { ShowDialog(); return accepted; }
        finally { timer.Stop(); }
    }
    internal static MessageBoxResult ShowPrompt(string text,string title,MessageBoxButton buttons=MessageBoxButton.OK,
        MessageBoxImage image=MessageBoxImage.None,MessageBoxResult initial=MessageBoxResult.None)
        => ShowPrompt(Application.Current?.MainWindow,text,title,buttons,image,initial);
    internal static MessageBoxResult ShowPrompt(Window? owner,string text,string title="Series Launcher",
        MessageBoxButton buttons=MessageBoxButton.OK,MessageBoxImage image=MessageBoxImage.None,MessageBoxResult initial=MessageBoxResult.None)
    {
        bool choice=buttons==MessageBoxButton.YesNo;
        var dialog=new LauncherDialog(title,text,choice?"Oui":"OK",choice?"Non":buttons==MessageBoxButton.OKCancel?"Annuler":null,
            initial is not (MessageBoxResult.No or MessageBoxResult.Cancel));
        bool ok=dialog.Ask(owner);
        return choice?(ok?MessageBoxResult.Yes:MessageBoxResult.No):
            ok || buttons==MessageBoxButton.OK ? MessageBoxResult.OK : MessageBoxResult.Cancel;
    }
}
