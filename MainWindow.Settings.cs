using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace LeonidaLauncher;

public partial class MainWindow
{
    private void SettingsKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        HideSettings(sender,e);
    }

    private void HideSettings(object sender, RoutedEventArgs e)
    {
        if (busy) return;
        SettingsOverlay.Visibility = Visibility.Collapsed;
        MainContent.IsEnabled = true;
        MoreButton.Focus();
        if (updateOfferPending) Dispatcher.InvokeAsync(OpenUpdateOffer);
    }

    private void SelectSettingsTab(int selected)
    {
        string[] labels = ["Graphismes", "Shaders et mémoire", "Mods", "Radio", "Contenus possédés", "Sauvegardes", "Dossiers et stockage"];
        SettingTabs.Children.Clear();
        SettingRows.Children.Clear();
        SettingScroll.ScrollToTop();
        for (int i=0;i<labels.Length;i++)
        {
            int tab=i;
            var button=new Button { Content=labels[i], Margin=new Thickness(0,0,0,6), Height=36,
                HorizontalContentAlignment=HorizontalAlignment.Left };
            if (i==selected) button.Style=(Style)FindResource("Primary");
            button.Click+=(_,_)=> { SelectSettingsTab(tab); SettingTabs.Children[tab].Focus(); };
            SettingTabs.Children.Add(button);
        }
        void Caption(string text) => SettingRows.Children.Add(new TextBlock { Text=text,
            Foreground=System.Windows.Media.Brushes.MistyRose, TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,5,0,10) });
        if(selected==3) { ShowRadio(MusicApps.Installed); return; }
        if (selected==1 && !NvidiaSelected)
            Caption("AMD · Resizable BAR doit être activé dans le BIOS (Above 4G Decoding + Re-Size BAR). La première préparation se fait avec Jouer (15 à 25 min). Charge ta partie dans la petite fenêtre. Les sauvegardes y sont copiées. F8 ouvre le panneau à gauche, F7 reste disponible pour Menyoo.");
        if(selected==0 && NvidiaSelected)
        {
            Caption("Moteur NVIDIA");
            var engine=new ComboBox { ItemsSource=new[]{"Nouveau moteur","Ancien moteur"},SelectedIndex=saved.LegacyNvidia?1:0 };
            SettingRows.Children.Add(engine);
            Caption("Rendu du nouveau moteur");
            var render=new ComboBox { ItemsSource=new[]{"Natif","Qualité","Performance"},SelectedIndex=saved.NvidiaScale switch {"0.5"=>2,"0.67"=>1,_=>0},IsEnabled=!saved.LegacyNvidia };
            SettingRows.Children.Add(render);
            Caption("Le 3× hors RTX 50 lance l’ancien moteur. Au premier lancement, les réglages sont adaptés à ton PC.");
            engine.SelectionChanged+=(_,_)=>{
                saved=saved with { LegacyNvidia=engine.SelectedIndex==1 };
                render.IsEnabled=!saved.LegacyNvidia;
                RefreshGraphicsOptions();
                SaveNvidiaChoice();
            };
            render.SelectionChanged+=(_,_)=>{
                saved=saved with { NvidiaScale=render.SelectedIndex switch {2=>"0.5",1=>"0.67",_=>"1"},NvidiaScaleChosen=true };
                SaveNvidiaChoice();
            };
            void SaveNvidiaChoice()
            {
                try { LauncherFiles.Save(saved); }
                catch(Exception ex) when(ex is System.IO.IOException or UnauthorizedAccessException) { Caption("Enregistrement impossible : "+ex.Message); }
            }
        }
        if(selected==1 && NvidiaSelected && !saved.LegacyNvidia)
            Caption("Clique sur Jouer pour préparer le nouveau moteur NVIDIA. Prévois 11 Gio et 30 minutes ou plus. Tu peux annuler et reprendre plus tard.");
        if (selected==1 && NvidiaSelected && saved.LegacyNvidia)
        {
            Caption("Le premier lancement prépare les shaders et les pipelines disponibles pour ta carte. Tu peux relancer cette étape sans ouvrir le jeu. Les caches existants sont conservés.");
            var prepare=new Button { Content="Précompiler les shaders et pipelines", Style=(Style)FindResource("Primary"), Margin=new Thickness(0,3,0,14) };
            prepare.Click+=(_,e)=> { HideSettings(prepare,e); PrepareOnly(); };
            SettingRows.Children.Add(prepare);
        }
        // The existing command items own validation, availability and persistence.
        foreach (var item in MoreButton.ContextMenu.Items.OfType<MenuItem>())
        {
            int group=item.Tag switch {
                "LargePages"=>1, "Menyoo" or "ViEmotes" or "CarLogos"=>2, "MusicRadio"=>3,
                "VintagePack" or "UltimatePack"=>4, _ when item.IsCheckable=>0,
                _=>Grid.GetRow(item)<5 ? 5 : 6 };
            if (group!=selected || item.Visibility!=Visibility.Visible) continue;
            if (item.IsCheckable) Switch(item);
            else
            {
                var button=new Button { Content=item.Header, ToolTip=item.ToolTip, Margin=new Thickness(0,2,0,4),
                    IsEnabled=item.IsEnabled, HorizontalContentAlignment=HorizontalAlignment.Left };
                button.Click+=(_,e)=> { HideSettings(button,e); item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); };
                SettingRows.Children.Add(button);
            }
        }
        if (selected==0) Caption("Un seul mode de couleurs à la fois. Désactive-le pour retrouver les couleurs d’origine.");
        if (selected==1 && PageStatus.Visibility==Visibility.Visible) Caption(PageStatus.Text);
        void Switch(MenuItem item)
        {
            var control=new CheckBox { Content=item.Header, Tag=item.Tag, Style=(Style)FindResource("PinkSwitch"),
                ToolTip=item.ToolTip, Margin=new Thickness(0,3,0,3), HorizontalContentAlignment=HorizontalAlignment.Stretch };
            ToolTipService.SetShowOnDisabled(control,true);
            control.SetBinding(IsEnabledProperty,new Binding("IsEnabled"){Source=item,Mode=BindingMode.OneWay});
            control.SetBinding(CheckBox.IsCheckedProperty,new Binding("IsChecked"){Source=item,Mode=BindingMode.OneWay});
            control.Click+=(_,_)=>{
                item.IsChecked=control.IsChecked==true;
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                control.GetBindingExpression(CheckBox.IsCheckedProperty)?.UpdateTarget();
            };
            SettingRows.Children.Add(control);
        }
    }
}
