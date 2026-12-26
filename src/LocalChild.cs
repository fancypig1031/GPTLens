using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Lens {
    internal enum LocalMode { Auto=0,Rules=1,Light=2,Full=3 }
    internal struct MachineState {
        public int Total,Free;
        public bool Blocked,FullScreen;
        public int Target(LocalMode mode){
            if(Blocked||mode==LocalMode.Rules||Total<6144)return 0;
            if(mode==LocalMode.Light||Total<14336)return 1;
            return 2;
        }
        public int Available(LocalMode mode){
            if(FullScreen||Free<1280)return 0;
            return Math.Min(Target(mode),Free<2304?1:2);
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Memory {public uint Size,Load;public ulong Physical,Available,Page,FreePage,Virtual,FreeVirtual,Extended;}
        [StructLayout(LayoutKind.Sequential)]
        struct Rect {public int Left,Top,Right,Bottom;}
        [StructLayout(LayoutKind.Sequential)]
        struct MonitorInfo {public int Size;public Rect Screen,Work;public int Flags;}
        [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx(ref Memory data);
        [DllImport("shell32.dll")]static extern int SHQueryUserNotificationState(out int state);
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr handle,out Rect rect);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr handle,StringBuilder s,int capacity);
        [DllImport("user32.dll")]static extern IntPtr MonitorFromWindow(IntPtr h,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
        // A small, conservative fallback for windowed games. No process
        // enumeration, title capture, graphics hooks or user input.
        internal static bool GameWindow(string cls){
            switch(cls){
                case "UnrealWindow":case "UnityWndClass":case "Valve001":
                case "RiotWindowClass":case "grcWindow":case "LWJGL":case "CryENGINE":return true;
                default:return false;
            }
        }
        static bool Busy(){
            int state;
            if(SHQueryUserNotificationState(out state)==0&&(state==3||state==4))return true;
            var window=GetForegroundWindow();
            if(window==IntPtr.Zero||window==GetShellWindow())return false;
            var cls=new StringBuilder(128);GetClassName(window,cls,cls.Capacity);
            if(cls.ToString()=="Progman"||cls.ToString()=="WorkerW"||cls.ToString()=="Shell_TrayWnd")return false;
            if(GameWindow(cls.ToString()))return true;
            Rect r;var info=new MonitorInfo{Size=Marshal.SizeOf(typeof(MonitorInfo))};
            if(!GetWindowRect(window,out r)||!GetMonitorInfo(MonitorFromWindow(window,2),ref info))return false;
            var screen=info.Screen;
            return r.Left<=screen.Left&&r.Top<=screen.Top&&r.Right>=screen.Right&&r.Bottom>=screen.Bottom;
        }
        internal static MachineState Read(){
            try{
                var m=new Memory{Size=(uint)Marshal.SizeOf(typeof(Memory))};
                if(GlobalMemoryStatusEx(ref m))return new MachineState{
                    Total=(int)(m.Physical/1048576),Free=(int)(m.Available/1048576),
                    Blocked=!Environment.Is64BitProcess||Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE")=="ARM64",
                    FullScreen=Busy()
                };
            }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
            return new MachineState{Blocked=true};
        }
    }

    // IPC contains at most one bounded question and answer at a time.
    // No command-line content, disk queues, loopback ports or external service.
    internal sealed class LocalWork {
        public string Prompt,Answer,Focus="";
        public ExcerptPair[] Sources;
        public bool Clipped;
        public int Inherited;
        internal string Key,Stamp,Group;
        internal long Ticks;
        internal DateTime Enqueued;
        internal bool AwaitingAcceptance;
        internal static LocalWork Make(Report r,Observation o){
            if(o.Live||o.Partial||r.MetadataOnly||o.Source=="手动"||o.Source=="Codex"&&!o.Stats.Finished||
                r.TestScore>=0||o.Answer.Length<4||o.Prompt.Length<1)return null;
            var q=LocalText.Prompt(o.Prompt);
            string parent,focus=QuestionTrail.Selected(o.Prompt,out parent);
            if(q.Length==0||q.Length<3&&focus.Length<5)return null;
            var pairs=o.Cited==null?null:o.Cited.Where(v=>v!=null).Take(2)
                .Select(v=>new ExcerptPair{Source=v.Source,Claim=v.Claim}).ToArray();
            return new LocalWork{Focus=focus,Sources=pairs,Prompt=LocalText.Cut(q,8192),Answer=LocalText.Cut(o.Answer,12000),
                Clipped=q.Length>8192||o.Answer.Length>12000,Key=r.RecordKey,Group=r.SessionKey,Inherited=o.Stats.LocalRules,
                Stamp=Data.Hash(r.RecordKey+"|"+o.Stats.LocalRules+"|"+q.Length+"|"+q+o.Answer+"|"+LocalJudge.Stamp(focus,o.Cited)),Ticks=r.At.ToUniversalTime().Ticks,
                Enqueued=DateTime.UtcNow};
        }
    }
    internal sealed class LocalChild : IDisposable {
        internal const string LightArg="--local-lens-lite",FullArg="--local-lens-full";
        internal static bool IsChild(string[] args){return args.Length==1&&(args[0]==LightArg||args[0]==FullArg);}
        internal static void Serve(bool full,string testRoot=null){
            try{
                using(var proc=Process.GetCurrentProcess())proc.PriorityClass=ProcessPriorityClass.BelowNormal;
                var utf=new UTF8Encoding(false,true);
                using(var input=new StreamReader(Console.OpenStandardInput(),utf,false,4096))
                using(var output=new StreamWriter(Console.OpenStandardOutput(),utf,4096){AutoFlush=true}){
                    if(input.ReadLine()!="lens-v1")return;
                    using(var model=new LocalJudge(new ModelPack(testRoot??ModelPack.DefaultRoot),full)){
                        var json=new JavaScriptSerializer{MaxJsonLength=160000,RecursionLimit=8};
                        output.WriteLine("ready");
                        for(;;){
                            string line=input.ReadLine();
                            if(line==null||line.Length>160000)return;
                            LocalReading result=null;
                            try{
                                var job=json.Deserialize<LocalWork>(line);
                                result=model.Read(job.Prompt,job.Answer,job.Clipped,job.Inherited,job.Focus,job.Sources);
                            }catch(ArgumentException){}catch(System.Text.RegularExpressions.RegexMatchTimeoutException){}
                            output.WriteLine(result==null?"-":json.Serialize(result));
                        }
                    }
                }
            }catch{Environment.ExitCode=31;}
        }
        readonly Process child;
        readonly StreamWriter send;
        readonly StreamReader receive;
        readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=160000,RecursionLimit=8};
        internal readonly int Tier;
        internal long Peak {get{child.Refresh();return child.PeakWorkingSet64;}}
        internal long Working {get{child.Refresh();return child.WorkingSet64;}}
        internal double Cpu {get{child.Refresh();return child.TotalProcessorTime.TotalMilliseconds;}}
        internal int Id {get{return child.Id;}}
        internal LocalChild(int tier,Func<bool> stop,string testExe=null,string testDir=null){
            Tier=tier;
            var exe=testExe??Assembly.GetExecutingAssembly().Location;
            var start=new ProcessStartInfo(exe,tier==2?FullArg:LightArg){
                UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                WorkingDirectory=testDir??Path.GetDirectoryName(exe)
            };
            child=Process.Start(start);
            try{
                child.BeginErrorReadLine();
                var utf=new UTF8Encoding(false,true);
                send=new StreamWriter(child.StandardInput.BaseStream,utf,4096){AutoFlush=true};
                receive=new StreamReader(child.StandardOutput.BaseStream,utf,false,4096);
                if(Call("lens-v1",stop,45000)!="ready")throw new IOException();
            }catch{Dispose();throw;}
        }
        void Wait(Task task,Stopwatch watch,Func<bool> stop,int deadline){
            while(!task.Wait(160)){
                if(stop())throw new OperationCanceledException();
                if(watch.ElapsedMilliseconds>deadline)throw new TimeoutException();
            }
        }
        string Call(string request,Func<bool> stop,int deadline){
            var watch=Stopwatch.StartNew();
            if(stop())throw new OperationCanceledException();
            Wait(send.WriteLineAsync(request),watch,stop,deadline);
            var read=receive.ReadLineAsync();
            Wait(read,watch,stop,deadline);
            var value=read.Result;
            if(value==null||value.Length>2048)throw new IOException();
            return value;
        }
        internal LocalReading Review(LocalWork work,Func<bool> stop){
            var response=Call(json.Serialize(work),stop,30000);
            if(response=="-")return null;
            var reading=json.Deserialize<LocalReading>(response);
            if(reading==null||!reading.Valid()||reading.Mode!=Tier)throw new InvalidDataException();
            return reading;
        }
        public void Dispose(){
            try{if(send!=null)send.Close();}catch{}
            try{if(!child.HasExited&&!child.WaitForExit(450)){child.Kill();child.WaitForExit(500);}}catch{}
            try{if(receive!=null)receive.Dispose();}catch{}
            child.Dispose();
        }
    }
}
