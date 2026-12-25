using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Lens {
    // Opt-in per click. No login, thread, turn, reset or credit operations.
    // Only the documented account/rateLimits/read response is deserialized.
    internal static class QuotaReader {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct FileInfoNative {
            public uint Size;
            [MarshalAs(UnmanagedType.LPWStr)]public string Path;
            public IntPtr Handle,Subject;
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct TrustData {
            public uint Size;
            public IntPtr Callbacks,Client;
            public uint Ui,Revocation,Choice;
            public IntPtr File;
            public uint Action;
            public IntPtr State,Url;
            public uint Flags,Context;
            public IntPtr Settings;
        }
        [DllImport("wintrust.dll",ExactSpelling=true)]
        static extern int WinVerifyTrust(IntPtr hwnd,ref Guid action,ref TrustData data);

        // The desktop app installs a versioned binary. Never resolve codex from
        // PATH, the workspace, a shell command, an alias or a downloaded script.
        internal static bool Trusted(string path){
            var file=new FileInfoNative{Size=(uint)Marshal.SizeOf(typeof(FileInfoNative)),Path=path};
            var p=Marshal.AllocHGlobal((int)file.Size);
            try{
                Marshal.StructureToPtr(file,p,false);
                var data=new TrustData{Size=(uint)Marshal.SizeOf(typeof(TrustData)),Ui=2,Choice=1,File=p,Flags=0x1000};
                var action=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
                if(WinVerifyTrust(new IntPtr(-1),ref action,ref data)!=0)return false;
                using(var signed=X509Certificate.CreateFromSignedFile(path))
                using(var cert=new X509Certificate2(signed)){
                    var name=cert.GetNameInfo(X509NameType.SimpleName,false);
                    return name=="OpenAI OpCo, LLC"||name=="OpenAI, L.L.C."||name=="OpenAI, Inc.";
                }
            }finally{
                Marshal.DestroyStructure(p,typeof(FileInfoNative));
                Marshal.FreeHGlobal(p);
            }
        }
        static string Installed(){
            var baseDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OpenAI","Codex","bin");
            if(!Directory.Exists(baseDir))return "";
            foreach(var candidate in new DirectoryInfo(baseDir).EnumerateDirectories()
                .Where(d=>Regex.IsMatch(d.Name,@"\A[0-9a-fA-F]{8,64}\z")&&(d.Attributes&FileAttributes.ReparsePoint)==0)
                .Select(d=>new FileInfo(Path.Combine(d.FullName,"codex.exe"))).Where(f=>f.Exists)
                .OrderByDescending(f=>f.LastWriteTimeUtc).Take(3)){
                if((candidate.Attributes&FileAttributes.ReparsePoint)==0&&Trusted(candidate.FullName))return candidate.FullName;
            }
            return "";
        }
        static Dictionary<string,object> Receive(StreamReader output,int identifier){
            for(int n=0;n<128;n++){
                var line=output.ReadLine();
                if(line==null||line.Length>1048576)return null;
                var msg=Data.Parse(line);
                if(msg.Get("method")!=null||Metrics.Num(msg,"id")!=identifier)continue;
                return msg.Get("error")==null?msg.Obj("result"):null;
            }
            return null;
        }
        internal static QuotaState Query(TextWriter input,StreamReader output){
            input.WriteLine(@"{""id"":1,""method"":""initialize"",""params"":{""clientInfo"":{""name"":""gpt_lens"",""title"":""GPT Lens"",""version"":""3.8.0""}}}");
            input.Flush();
            if(Receive(output,1)==null)return null;
            input.WriteLine(@"{""method"":""initialized"",""params"":{}}");
            input.WriteLine(@"{""id"":2,""method"":""account/rateLimits/read"",""params"":{}}");
            input.Flush();
            var result=Receive(output,2);
            return result==null?null:QuotaState.FromAccount(result,DateTime.Now);
        }
        public static QuotaState Read(out string notice){
            notice="刷新失败，已保留上次记录";
            try{
                string path=Installed();
                if(path==""){notice="未找到通过签名校验的 Codex 桌面组件";return null;}
                using(var proc=new Process()){
                    proc.StartInfo=new ProcessStartInfo(path,"app-server --listen stdio://"){
                        WorkingDirectory=Path.GetDirectoryName(path),UseShellExecute=false,CreateNoWindow=true,
                        WindowStyle=ProcessWindowStyle.Hidden,RedirectStandardInput=true,
                        RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8
                    };
                    if(!proc.Start())return null;
                    try{
                        proc.ErrorDataReceived+=delegate{};
                        proc.BeginErrorReadLine();
                        using(var timer=new Timer(_=>Stop(proc),null,15000,Timeout.Infinite)){
                            var state=Query(proc.StandardInput,proc.StandardOutput);
                            notice=state==null?"未读到账户额度，请检查 Codex 登录和网络":"";
                            return state;
                        }
                    }finally{
                        try{proc.StandardInput.Close();if(!proc.WaitForExit(1200))Stop(proc);}catch{Stop(proc);}
                    }
                }
            }catch{return null;}
        }
        static void Stop(Process child){
            // This is always the private stdio child created by this click.
            try{if(!child.HasExited)child.Kill();}catch{}
        }
    }
}
