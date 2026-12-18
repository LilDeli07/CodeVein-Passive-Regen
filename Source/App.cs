using System;
using System.IO;
using System.Reflection;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Windows.Input;
[assembly: AssemblyTitle("CODE VEIN - Passive HP & Ichor Regen")]
[assembly: AssemblyDescription("Configurable passive regeneration for offline play")]
[assembly: AssemblyProduct("Passive HP & Ichor Regen")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

internal class Editor {
    readonly Func<bool> running;
    string root, path, problem;
    readonly TextBox[] input=new TextBox[4];
    readonly Border[] boxes=new Border[4];
    readonly TextBlock status;
    readonly Button save,back;
    readonly DispatcherTimer timer=new DispatcherTimer();
    internal readonly Window win;
    static readonly string[] errors={
        "Enter 0 to 100 for HP. Use at most one decimal place.",
        "Enter 0.1 to 600 seconds for HP. Use at most one decimal place.",
        "Enter a whole number from 0 to 100 for Ichor.",
        "Enter 0.1 to 600 seconds for Ichor. Use at most one decimal place."};
    bool loading,open;
    string notice="";
    byte[] disk;
    Rates current,prior;
    public T Find<T>(string name) where T:class {return (T)win.FindName(name);}
    static Brush ColorBrush(string s){return (Brush)new BrushConverter().ConvertFromString(s);}
    public Editor(string game,Func<bool> isRunning) {
        running=isRunning;
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Editor.xaml"))
            win=(Window)XamlReader.Load(stream);
        win.Language=System.Windows.Markup.XmlLanguage.GetLanguage("en-US");
        var fit=Find<Viewbox>("Fit");
        fit.MaxHeight=Math.Max(300,SystemParameters.WorkArea.Height-64);
        fit.MaxWidth=Math.Max(360,SystemParameters.WorkArea.Width-36);
        save=Find<Button>("Save");back=Find<Button>("Back");
        status=Find<TextBlock>("Status");
        for(int j=0;j<4;j++) {
            int k=j;
            input[k]=Find<TextBox>("V"+k);
            boxes[k]=Find<Border>("B"+k);
            input[k].TextChanged+=delegate{if(!loading){notice="";Refresh();}};
            input[k].GotKeyboardFocus+=delegate{input[k].SelectAll();Refresh();};
            input[k].LostKeyboardFocus+=delegate{Refresh();};
            input[k].PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Up || e.Key==Key.Down){Step(k,e.Key==Key.Up?1:-1);e.Handled=true;}
                if(e.Key==Key.Enter){Keyboard.ClearFocus();e.Handled=true;}
            };
            Find<RepeatButton>("P"+k).Click+=delegate{Step(k,1);};
            Find<RepeatButton>("M"+k).Click+=delegate{Step(k,-1);};
        }
        Find<Button>("Reset").Click+=delegate{Set(Rates.Default,"Default settings loaded. Save to apply them.");};
        back.Click+=delegate{if(prior!=null)Set(prior,"Previous settings loaded. Save to apply them.");};
        Find<Button>("Browse").Click+=delegate{Browse();};
        save.Click+=delegate{Commit();};
        win.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.S && Keyboard.Modifiers==ModifierKeys.Control){if(save.IsEnabled)Commit();e.Handled=true;}
        };
        win.Closing+=(s,e)=>{e.Cancel=!CanDiscard();};
        timer.Interval=TimeSpan.FromSeconds(1);
        timer.Tick+=delegate{
            bool active=running();
            if(open!=active){
                open=active;notice="";
                if(!active && current==null && root!=null)SelectGame(root);
                else Refresh();
            }
        };
        win.Loaded+=delegate{timer.Start();};
        win.Closed+=delegate{timer.Stop();};
        open=running();
        SelectGame(game);
    }
    bool CanDiscard(){
        if(current==null || current.Same(Input()))return true;
        var prompt=new Window{
            Owner=win,Title="Passive HP & Ichor Regen",ResizeMode=ResizeMode.NoResize,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,
            Background=win.Background,SizeToContent=SizeToContent.WidthAndHeight};
        var panel=new StackPanel{Margin=new Thickness(22)};
        panel.Children.Add(new TextBlock{Text="Discard your unsaved changes?",Foreground=Brushes.White,FontSize=17});
        var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,20,0,0)};
        var stay=new Button{Content="Keep editing",IsCancel=true,IsDefault=true,Width=136,Foreground=Brushes.White};
        var leave=new Button{Content="Discard",Width=120,Margin=new Thickness(10,0,0,0),Foreground=Brushes.White,Background=ColorBrush("#BF3454")};
        stay.Style=leave.Style=(Style)win.Resources[typeof(Button)];
        stay.Click+=delegate{prompt.DialogResult=false;};
        leave.Click+=delegate{prompt.DialogResult=true;};
        row.Children.Add(stay);row.Children.Add(leave);
        panel.Children.Add(row);prompt.Content=panel;
        return prompt.ShowDialog()==true;
    }
    void Browse(){
        try{
            var picker=new Microsoft.Win32.OpenFileDialog{
                Title="Select CodeVein.exe in the main game folder",
                Filter="CODE VEIN (CodeVein.exe)|CodeVein.exe",Multiselect=false,CheckFileExists=true};
            if(root!=null && Directory.Exists(root))picker.InitialDirectory=root;
            if(picker.ShowDialog(win)!=true)return;
            if(!string.Equals(Path.GetFileName(picker.FileName),"CodeVein.exe",StringComparison.OrdinalIgnoreCase)){
                Message("Select CodeVein.exe in the main game folder.",true);return;
            }
            if(CanDiscard())SelectGame(Path.GetDirectoryName(picker.FileName));
        }catch(Exception){Message("Could not select the game folder. Try opening the editor from the game folder.",true);}
    }
    static string Explain(Exception e) {
        if(e is InvalidDataException && e.TargetSite!=null && e.TargetSite.Module.Assembly==typeof(Editor).Assembly)return e.Message;
        if(e is InvalidDataException || e is EndOfStreamException)return GameData.Unsupported;
        if(e is UnauthorizedAccessException)return "Access denied. Check the game folder permissions.";
        if(e is PathTooLongException)return "The game folder path is too long. Use a shorter Steam library path.";
        if(e is IOException)return "Could not access a file. Close the game and check the folder and available space.";
        return "Could not process the mod files. Check your game version and reopen this app.";
    }
    internal void SelectGame(string game) {
        root=game;path=null;current=null;disk=null;prior=null;problem="";
        back.Visibility=Visibility.Collapsed;
        save.Content="Install mod";
        var location=Find<TextBlock>("Location");
        location.Text=game??"Choose CodeVein.exe to get started.";
        location.ToolTip=game;
        if(game!=null)try{
            Pak.Initialize(game);
            path=Pak.Target(game);
            if(File.Exists(path)) {
                var bytes=Pak.Read(path);
                current=Pak.Decode(bytes);
                disk=bytes;
                save.Content="Save changes";
                ReadBackup();
            }else current=Rates.Default;
        }catch(Exception ex){current=null;problem=Explain(ex);}
        Find<Grid>("Fields").IsEnabled=current!=null;
        Find<Button>("Reset").IsEnabled=current!=null;
        Set(current??Rates.Default,"");
    }
    void ReadBackup(){
        prior=null;
        if(File.Exists(path+".bak"))try{prior=Pak.Decode(Pak.Read(path+".bak"));}catch(Exception){prior=null;}
        back.Visibility=prior==null?Visibility.Collapsed:Visibility.Visible;
    }
    internal static string Fmt(decimal d){return d.ToString("0.#",CultureInfo.InvariantCulture);}
    static string Preview(decimal value,decimal time,int k) {
        string u=k==0?"% max HP":" Ichor";
        if(value==0)return "Off";
        decimal amount=value/time;
        bool slow=amount<0.01m;
        return (slow?amount*60m:amount).ToString("0.##",CultureInfo.InvariantCulture)+u+(slow?" per minute":" per second");
    }
    internal void Set(Rates values,string text) {
        loading=true;
        var all=values.All;
        for(int j=0;j<4;j++)input[j].Text=Fmt(all[j]);
        notice=text;loading=false;Refresh();
    }
    internal bool Get(int k,out decimal value) {
        var str=input[k].Text.Trim().Replace(',','.');
        return decimal.TryParse(str, NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value) && Rates.Valid(k,value);
    }
    internal Rates Input(){
        decimal[] a=new decimal[4];
        for(int j=0;j<4;j++)if(!Get(j,out a[j]))return null;
        return new Rates(a[0],a[1],a[2],a[3]);
    }
    void Step(int k,int dir) {
        decimal value;
        if(!Get(k,out value))value=(current??Rates.Default).All[k];
        decimal step=k==2?1m:(value<1m || (dir<0 && value==1m)?0.1m:0.5m);
        input[k].Text=Fmt(Math.Max(Rates.Min(k),Math.Min(Rates.Max(k),value+step*dir)));
    }
    void Message(string text,bool error) {
        status.Text=text;status.Foreground=ColorBrush(error?"#FF9D9F":"#91D9BE");
    }
    internal void Refresh(){
        if(loading || input[3]==null)return;
        int issue=-1;
        decimal[] a=new decimal[4];
        bool[] valid=new bool[4];
        for(int j=0;j<4;j++){
            valid[j]=Get(j,out a[j]);
            if(!valid[j] && issue<0)issue=j;
            boxes[j].BorderBrush=ColorBrush(!valid[j]?"#FC5568":input[j].IsKeyboardFocused?(j<2?"#FF869A":"#6CDAE5"):"#41414E");
        }
        foreach(int k in new[]{0,2})Find<TextBlock>("Rate"+k).Text=valid[k] && valid[k+1]?Preview(a[k],a[k+1],k):"Check values";
        save.IsEnabled=current!=null && issue<0 && !open;
        if(open){Message("Close CODE VEIN before installing or saving.",true);return;}
        if(current==null){
            Message(problem!=""?problem:"Click Browse to select your game installation.",problem!="");return;
        }
        if(issue>=0){Message(errors[issue],true);return;}
        if(notice!="")Message(notice,false);
        else if(disk==null)Message("Choose your settings, then click Install mod.",false);
        else if(current.Same(Input()))Message("These settings are saved in your mod.",false);
        else Message("Unsaved changes. Save to apply them on the next launch.",false);
    }
    internal void Commit() {
        Rates r=Input();
        if(current==null || r==null)return;
        try{
            bool first=disk==null;
            disk=Pak.Save(root,disk,r,running);
            save.Content="Save changes";
            current=Pak.Decode(disk);
            ReadBackup();
            Set(current,(first?"Mod installed.":"Settings saved.")+" Start CODE VEIN in Offline mode.");
        }catch(Exception e){Message(Explain(e),true);}
    }
}

internal static class Program {
    [STAThread] public static void Main(){
        try{
            var app=new Application();
            var editor=new Editor(GameData.Find(),Pak.Running);
            app.Run(editor.win);
        }catch(Exception){
            MessageBox.Show("Could not start the editor. Extract the ZIP and check the requirements in README.txt.","CODE VEIN",MessageBoxButton.OK,MessageBoxImage.Error);
        }
    }
}
