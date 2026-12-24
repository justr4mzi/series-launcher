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
        string[] labels = ["Graphismes", "Shaders et mémoire", "Mods et radio", "Contenus possédés", "Sauvegardes", "Dossiers et stockage"];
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
        if (selected==1)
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
                "LargePages"=>1, "Menyoo" or "ViEmotes" or "CarLogos" or "MusicRadio"=>2,
                "VintagePack" or "UltimatePack"=>3, _ when item.IsCheckable=>0,
                _=>Grid.GetRow(item)<5 ? 4 : 5 };
            if (group!=selected || item.Visibility!=Visibility.Visible) continue;
            if (item.Tag is "MusicRadio")
            {
                Caption("Radio musicale");
                foreach (MenuItem service in item.Items) Switch(service);
            }
            else if (item.IsCheckable) Switch(item);
            else
            {
                var button=new Button { Content=item.Header, ToolTip=item.ToolTip, Margin=new Thickness(0,2,0,4),
                    IsEnabled=item.IsEnabled, HorizontalContentAlignment=HorizontalAlignment.Left };
                button.Click+=(_,e)=> { HideSettings(button,e); item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); };
                SettingRows.Children.Add(button);
            }
        }
        if (selected==0) Caption("Les filtres SDR sont exclusifs. Désactive le filtre sélectionné pour retrouver les couleurs d’origine.");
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
