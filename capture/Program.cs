using System;
using System.IO;
using System.Text;
namespace Lens {
    internal static class Capture {
        public static int Main(string[] args){
            if(args.Length!=1||args[0]!="--post-model-request")return 0;
            try{
                using(var stream=Console.OpenStandardInput())
                using(var input=new StreamReader(stream,new UTF8Encoding(false,true),true)){
                    var chars=new char[65537];
                    int n=input.ReadBlock(chars,0,chars.Length);
                    string folder=RequestJournal.DefaultPath;
#if FIXTURE
                    folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"isolated-journal");
#endif
                    if(n>0&&n<=65536)new RequestJournal(folder).Write(new string(chars,0,n));
                }
                return 0;
            }catch{
                // Do not echo input, file paths, exception messages or user data.
                try{Console.Error.WriteLine("GPT Lens could not store the local request receipt.");}catch{}
                return 1;
            }
        }
    }
}
