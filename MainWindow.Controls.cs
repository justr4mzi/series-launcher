using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LeonidaLauncher;

internal static class Ini45
{
    internal static string Change(string text, string? section, Dictionary<string,string> values)
    {
        string nl = text.Contains("\r\n") ? "\r\n" : "\n";
        var left = new Dictionary<string,string>(values,StringComparer.OrdinalIgnoreCase);
        bool active = section == null, found = active;
        var output = new StringBuilder();
        void AppendMissing()
        {
            if (left.Count == 0) return;
            if (output.Length > 0 && output[^1] != '\n') output.Append(nl);
            foreach(var pair in left) output.Append($"{pair.Key} = {pair.Value}{nl}");
            left.Clear();
        }
        foreach (Match line in Regex.Matches(text, @"[^\n]+(?:\n|$)|\n"))
        {
            string s = line.Value;
            var header = Regex.Match(s, @"^\s*\[([^\]]+)\]");
            if (section != null && header.Success)
            {
                if (active) AppendMissing();
                active = header.Groups[1].Value.Trim().Equals(section,StringComparison.OrdinalIgnoreCase);
                found |= active;
            }
            var m = Regex.Match(s, @"^[ \t]*(\w+)[ \t]*=[ \t]*([^;#\r\n]*?)\s*(?:[;#]|$)");
            if (active && m.Success && values.TryGetValue(m.Groups[1].Value,out var v))
            {
                var old = m.Groups[2];
                s = s.Remove(old.Index,old.Length).Insert(old.Index,v);
                left.Remove(m.Groups[1].Value);
            }
            output.Append(s);
        }
        if (!found && left.Count>0) output.Append($"{nl}[{section}]{nl}");
        AppendMissing();
        return output.ToString();
    }

    internal static Dictionary<string,string> Read(string text,string? section=null)
    {
        var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        bool active=section==null;
        foreach(string raw in text.Split('\n'))
        {
            string s=raw.Split(';','#')[0].Trim();
            if(section!=null && s.StartsWith('[')) active=s.Equals($"[{section}]",StringComparison.OrdinalIgnoreCase);
            else if(active && s.IndexOf('=') is int i && i>0) result[s[..i].Trim()]=s[(i+1)..].Trim();
        }
        return result;
    }
    internal static void Save(string path,string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            bool bom=File.Exists(path) && File.ReadAllBytes(path).AsSpan().StartsWith(Encoding.UTF8.GetPreamble());
            File.WriteAllText(tmp,text,new UTF8Encoding(bom));
            File.Move(tmp,path,true);
        } finally { File.Delete(tmp); }
    }
}

public partial class MainWindow
{
    private void EditPad(object sender,RoutedEventArgs e) => ControlsPage("Manette",(page,rows,bar)=>{
        string path=Path.Combine(LauncherFiles.TitleData,"settings.ini");
        var existing=Ini45.Read(File.Exists(path)?File.ReadAllText(path):"","controller");
        var changes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var solo=new CheckBox{Content="Manette seule",IsChecked=saved.PadOnly,Foreground=Brushes.White,Margin=new Thickness(0,8,0,12)};
        rows.Children.Add(solo);
        void Option(StackPanel panel,string name,string caption,params string[] values)
        {
            string key="controller_"+name;
            var box=new ComboBox{ItemsSource=values.Prepend("Par défaut").ToArray()};
            box.SelectedIndex=Array.FindIndex(values,x=>x.Equals(existing.GetValueOrDefault(key),StringComparison.OrdinalIgnoreCase))+1;
            box.SelectionChanged+=(_,_)=>changes[key]=box.SelectedIndex==0?"default":(string)box.SelectedItem;
            ControlRow(panel,caption,box);
        }
        string[] Levels(int max)=>Enumerable.Range(1,max).Select(n=>n.ToString()).Prepend("off").ToArray();
        if(Hardware.HasDualSense()){
            Option(rows,"vibration_strength","Vibrations",Levels(10));
            foreach(var (suffix,label) in new[]{("strength","Gâchettes adaptatives"),("aim","Visée"),("shoot","Tir"),("brake","Frein"),("gas","Accélérateur")})
                Option(rows,"trigger_"+suffix,label,Levels(20));
            Option(rows,"trigger_stiffness","Dureté des gâchettes",Levels(10));
            Option(rows,"haptics_boost","Vibrations fines renforcées","off","low","medium","high","max");
            Option(rows,"light_bar","Barre lumineuse","off","on");
            foreach(var (suffix,label) in new[]{("color","générale"),("jason","Jason"),("lucia","Lucia")})
                Option(rows,"light_bar_"+suffix,"Couleur "+label,"blue","red","amber","magenta","green","purple","white");
            Option(rows,"wanted_stars","Étoiles de recherche","off","on");
            Option(rows,"speaker","Haut-parleur","off","on","both");
            Option(rows,"speaker_volume","Volume du haut-parleur",Levels(10)[1..]);
            Option(rows,"speaker_phone","Téléphone","off","on");
            Option(rows,"cop_scanner","Radio de police","off","on");
            Option(rows,"mute_button","Bouton micro","off","controller speaker");
            Option(rows,"touchpad","Pavé tactile","off","map","swipes","map and swipes");
            Option(rows,"touchpad_sensitivity","Sensibilité du pavé tactile",Levels(10)[1..]);
            Option(rows,"touchpad_invert","Inverser le pavé tactile","off","on");
            string[] swipe=["off","cross","circle","square","triangle","L1","R1","L2","R2","L3","R3","d-pad up","d-pad down","d-pad left","d-pad right","options","touchpad click"];
            foreach(var (direction,label) in new[]{("up","haut"),("down","bas"),("left","gauche"),("right","droite")}) {
                Option(rows,"swipe_"+direction,"Balayage : "+label,swipe);
                Option(rows,"swipe_"+direction+"_hold","Balayage maintenu : "+label,swipe);
            }
            Option(rows,"connection","Connexion","auto","bluetooth","usb");
            if(Hardware.HasDualSenseEdge()){
                Option(rows,"edge_left_paddle","Palette gauche",swipe);
                Option(rows,"edge_right_paddle","Palette droite",swipe);
                Option(rows,"edge_left_fn","Fn gauche",swipe);
                Option(rows,"edge_right_fn","Fn droite",swipe);
            }
        }
        string[] names="cross circle square triangle l1 r1 l2 r2 l3 r3 up down left right options touchpad_click".Split(' ');
        string[] buttons=["cross / A","circle / B","square / X","triangle / Y","L1 / LB","R1 / RB","L2 / LT","R2 / RT","L3 / LS","R3 / RS","d-pad up","d-pad down","d-pad left","d-pad right","options / Menu","touchpad click / View"];
        foreach(var (prefix,title) in new[]{("","À pied"),("drive_","Voiture"),("boat_","Bateau"),("fly_","Avion"),("drone_","Drone")}){
            var group=new StackPanel();
            rows.Children.Add(new Expander{Header=title,Content=group,Foreground=Brushes.LightPink,Margin=new Thickness(0,10,0,4)});
            for(int i=0;i<names.Length;i++)Option(group,"remap_"+prefix+names[i],buttons[i],buttons);
        }
        return ()=>{
            if(changes.Count>0)Ini45.Save(path,Ini45.Change(File.Exists(path)?File.ReadAllText(path):"","controller",changes));
            var config=saved with {PadOnly=solo.IsChecked==true};
            LauncherFiles.Save(config);saved=config;
        };
    });
    private void ControlsPage(string title,Func<Window,StackPanel,StackPanel,Action> populate)
    {
        if ((Gpu.SelectedItem as GraphicsChoice)?.Card?.Vendor==0x8086) {
            MessageBox.Show(this,"Ces réglages nécessitent le moteur AMD ou NVIDIA.",title); return;
        }
        var page=new Window {Owner=this,Title=title,Width=530,Height=Math.Min(670,SystemParameters.WorkArea.Height-35),
            MinWidth=460,MinHeight=340,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Background=new SolidColorBrush(Color.FromRgb(32,20,33)),Foreground=Brushes.White,FontSize=14};
        var dock=new DockPanel{Margin=new Thickness(20)};
        var bar=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
        DockPanel.SetDock(bar,Dock.Bottom); dock.Children.Add(bar);
        var rows=new StackPanel();
        dock.Children.Add(new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        page.Content=dock;
        try {
            var save=populate(page,rows,bar);
            var ok=new Button{Content="Enregistrer",Padding=new Thickness(12,6,12,6),Margin=new Thickness(8,0,0,0),Background=Brushes.LightPink};
            ok.Click+=(_,_)=>{try {save();page.Close();} catch(Exception ex){MessageBox.Show(page,ex.Message,title);}};
            bar.Children.Add(ok);
            page.ShowDialog();
        } catch(Exception ex){MessageBox.Show(this,ex.Message,title);}
    }
    private static void ControlRow(StackPanel rows,string caption,Control input)
    {
        var row=new DockPanel{Margin=new Thickness(0,4,8,4)};
        input.Width=185; input.MinHeight=30;
        DockPanel.SetDock(input,Dock.Right);row.Children.Add(input);
        row.Children.Add(new TextBlock{Text=caption,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});
        rows.Children.Add(row);
    }
    private void EditKeys(object sender,RoutedEventArgs e) => ControlsPage("Touches",(page,rows,bar)=>{
        bool az=Hardware.IsAzerty();
        string path=LauncherFiles.BindingPath(az);
        string template=LauncherFiles.BindingDefaults(az);
        var defaults=Ini45.Read(template);
        string original=File.Exists(path)?File.ReadAllText(path):template;
        var keys=Ini45.Read(original);
        var edits=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var buttons=new Dictionary<string,Button>();
        var gas=new CheckBox{Content="Accélération progressive au clavier",Foreground=Brushes.White,Margin=new Thickness(0,8,0,12),IsChecked=keys.GetValueOrDefault("GasRiseMs","0")!="0"};
        rows.Children.Add(gas);
        (string id,string label,int context)[] actions=[
            ("MoveUp","Avancer",7),("MoveLeft","Gauche",7),("MoveDown","Reculer",7),("MoveRight","Droite",7),
            ("A","Courir",1),("X","Sauter",1),("LS","S’accroupir",1),("B","Recharger",1),("Y","Entrer / sortir",7),
            ("DpadRight","Interagir",1),("RB","Se couvrir",1),("LB","Roue des armes",1),("LT","Viser",1),("RT","Tirer",1),
            ("RS","Regarder derrière",1),("SwitchShoulder","Changer d’épaule",1),("QuickThrow","Lancer rapide",1),
            ("View","Caméra",7),("Focus","Focus",1),("Dive","Plonger",1),("Headlights","Phares",2),("Horn","Klaxon",2),("Handbrake","Frein à main",2),
            ("AircraftYawLeft","Avion · lacet gauche",4),("AircraftYawRight","Avion · lacet droit",4),
            ("AircraftPitchForward","Avion · piquer",4),("AircraftPitchBack","Avion · cabrer",4)];
        string? pending=null;
        string Value(string id)=>edits.GetValueOrDefault(id,keys.GetValueOrDefault(id,defaults[id]));
        void Refresh(){
            foreach(var (id,b) in buttons) b.Content=id==pending?"Appuyez…":Value(id).Replace("Mouse","Souris ").Replace("Shift","Maj").Replace("Space","Espace").Replace("CapsLock","Verr. Maj");
        }
        void Capture(string token){
            if(pending is not string id)return;
            pending=null;
            int context=actions.First(x=>x.id==id).context;
            bool Shared(string other) => (token,id,other) is ("X","X","SwitchShoulder") or ("X","SwitchShoulder","X")
                or ("Ctrl","LS","Dive") or ("Ctrl","Dive","LS");
            var conflict=actions.FirstOrDefault(x=>x.id!=id && !Shared(x.id) && (x.context&context)!=0 &&
                Value(x.id).Split(',',StringSplitOptions.TrimEntries).Contains(token,StringComparer.OrdinalIgnoreCase));
            if(conflict.id==null || MessageBox.Show(page,$"Déjà utilisée pour « {conflict.label} ». Utiliser aussi cette touche ?","Conflit",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
                edits[id]=token;
            Refresh();
        }
        foreach(var action in actions){
            var b=buttons[action.id]=new Button();
            b.Click+=(_,_)=>{pending=action.id;Refresh();};
            ControlRow(rows,action.label,b);
        }
        page.PreviewKeyDown+=(_,ev)=>{
            if(pending==null)return;
            ev.Handled=true;
            var key=ev.Key==Key.System?ev.SystemKey:ev.Key;
            if(key==Key.Escape){pending=null;Refresh();return;}
            string token=key switch{
                Key.LeftShift or Key.RightShift=>"Shift",Key.LeftCtrl or Key.RightCtrl=>"Ctrl",Key.LeftAlt or Key.RightAlt=>"Alt",
                Key.CapsLock=>"CapsLock",Key.Return=>"Enter",Key.Back=>"Backspace",
                >=Key.D0 and <=Key.D9=>key.ToString()[1..],>=Key.A and <=Key.Z or Key.Tab or Key.Space or Key.Up or Key.Down or Key.Left or Key.Right=>key.ToString(),
                _=>""};
            if(token!="")Capture(token);else MessageBox.Show(page,"Touche indisponible. Échap pour annuler.");
        };
        page.PreviewMouseDown+=(_,ev)=>{if(pending!=null){ev.Handled=true;Capture(ev.ChangedButton switch{
            MouseButton.Left=>"Mouse1",MouseButton.Right=>"Mouse2",MouseButton.Middle=>"Mouse3",MouseButton.XButton1=>"Mouse4",_=>"Mouse5"});}};
        var reset=new Button{Content="Touches d'origine",Padding=new Thickness(10,6,10,6)};
        reset.Click+=(_,_)=>{foreach(var a in actions)edits[a.id]=defaults[a.id];gas.IsChecked=false;pending=null;Refresh();};
        bar.Children.Add(reset);Refresh();
        return ()=>{edits["GasRiseMs"]=gas.IsChecked==true?"700":"0";Ini45.Save(path,Ini45.Change(original,null,edits));};
    });
}
