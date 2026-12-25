using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Threading;
using System.IO;
using System.Globalization;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
namespace Lens {
    // Manual, opt-in hardware check, counts messages for this one test HWND.
    // No network, local histories, tray icon, or access to other processes.
    internal static class RenderProbe {
        static string output=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"render-probe.txt");
        static int sizes,layouts;
        static Dictionary<int,int> messages=new Dictionary<int,int>();
        static IntPtr CountMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled){
            int n;messages.TryGetValue(msg,out n);messages[msg]=n+1;
            return IntPtr.Zero;
        }
        static void Note(string line){File.AppendAllText(output,line+Environment.NewLine);}
        [STAThread]public static void Main(){
            try{Run();}catch(Exception e){Note("Error "+e.GetType().Name);Environment.ExitCode=1;}
        }
        static void Run(){
            File.WriteAllText(output,"WPF window, CPU milliseconds per second\n");
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var panel=new LensApp(true);
            var win=panel.window;
            win.Title="GPT Lens · 显示性能测试";
            win.ShowActivated=false;win.ShowInTaskbar=true;
            win.Top=SystemParameters.WorkArea.Top+60;
            win.Left=Math.Max(SystemParameters.WorkArea.Left+5,SystemParameters.WorkArea.Right-782);
#if OPAQUE
            win.AllowsTransparency=false;
            win.Background=panel.UI<Border>("Card").Background;
            panel.UI<Border>("Card").Margin=new Thickness(0);
            panel.UI<Border>("Card").Effect=null;
            win.Title+="（实色）";
#endif
            panel.Accept(Analysis.Evaluate(new Observation{Id="local",Live=true,Source="Codex",Selection="gpt-5"}));
            panel.UI<TextBlock>("Brand").Text="显示测试";
            panel.UI<TextBlock>("Verdict").Text="显示性能测试";
            panel.UI<TextBlock>("Reason").Text="只测窗口绘制，完成后自动关闭。";
            var original=panel.UI<Button>("Challenge");
            var parent=(Grid)original.Parent;
            parent.Children.Remove(original);
            var action=new Button{Content="开始测试",HorizontalAlignment=HorizontalAlignment.Right,
                                  Foreground=original.Foreground,Background=original.Background};
            parent.Children.Add(action);
            foreach(var id in new[]{"Details","History","Pause","Mini","Hide","Settings"})panel.UI<Button>(id).IsEnabled=false;
            panel.UI<Border>("Summary").IsHitTestVisible=false;
            win.SizeChanged+=delegate{sizes++;};
            win.LayoutUpdated+=delegate{layouts++;};
            win.Show();
            var source=(HwndSource)PresentationSource.FromVisual(win);
            source.AddHook(CountMessage);
            var card=panel.UI<Border>("Card");
            var effect=card.Effect;
            var modes=new[]{"original","without-shadow","cached","software","software-plain","manual-GPU","no-taskbar"};
            int i=0;
            Note("GPU tier="+(RenderCapability.Tier>>16)+" DPI scale="+source.CompositionTarget.TransformToDevice.M11);
            var p=Process.GetCurrentProcess();
            var time=Stopwatch.StartNew();
            var before=p.TotalProcessorTime;
            bool warmed=false;
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(850)};
            timer.Tick+=delegate{
                if(!warmed){
                    before=p.TotalProcessorTime;sizes=layouts=0;messages.Clear();time.Restart();
                    warmed=true;timer.Interval=TimeSpan.FromMilliseconds(1950);return;
                }
                var rate=(p.TotalProcessorTime-before).TotalMilliseconds/time.Elapsed.TotalSeconds;
                Note(modes[i]+" CPU="+rate.ToString("F2",CultureInfo.InvariantCulture)+" size changes="+sizes+" layouts="+layouts+
                     " active="+win.IsActive+" messages="+String.Join(" ",messages.OrderByDescending(x=>x.Value).Take(7).Select(x=>x.Key.ToString("X")+":"+x.Value)));
                i++;
                if(i==modes.Length){timer.Stop();win.Close();Note("DONE");app.Shutdown();return;}
                if(i==1)card.Effect=null;
                if(i==2){card.Effect=effect;card.CacheMode=new BitmapCache();}
                if(i==3){card.CacheMode=null;source.CompositionTarget.RenderMode=RenderMode.SoftwareOnly;}
                if(i==4)card.Effect=null;
                if(i==5){
                    card.Effect=effect;double h=win.ActualHeight,w=win.ActualWidth;
                    win.SizeToContent=SizeToContent.Manual;win.Height=h;win.Width=w;
                    source.CompositionTarget.RenderMode=RenderMode.Default;
                }
                if(i==6)win.ShowInTaskbar=false;
                warmed=false;timer.Interval=TimeSpan.FromMilliseconds(550);
            };
            var idle=new DispatcherTimer{Interval=TimeSpan.FromSeconds(35)};
            idle.Tick+=delegate{idle.Stop();timer.Start();};
            // The probe does not copy text or trigger the app's challenge.
            action.Click+=(s,e)=>{
                if(timer.IsEnabled)return;
                idle.Stop();action.Content="测试中…";timer.Start();
            };
            win.Closed+=delegate{app.Shutdown();};
            idle.Start();app.Run();
        }
    }
}
