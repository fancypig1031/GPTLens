using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Lens {
    // Small CPU-only binding to the pinned ORT C API v24. The only entry
    // points this worker accepts are the two fixed graphs in ModelPack.
    // Slots are the append-only OrtApi table in onnxruntime_c_api.h, v1.24.3.
    internal sealed class LocalOrt : IDisposable {
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr LoadLibraryEx(string file,IntPtr reserved,uint flags);
        [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)]
        static extern IntPtr GetProcAddress(IntPtr library,string name);
        delegate IntPtr BaseApi();
        delegate IntPtr GetApi(int version);
        delegate IntPtr One(IntPtr p);
        delegate IntPtr Init(int level,[MarshalAs(UnmanagedType.LPStr)]string label,out IntPtr p);
        delegate IntPtr Session(IntPtr env,[MarshalAs(UnmanagedType.LPWStr)]string model,IntPtr options,out IntPtr p);
        delegate IntPtr Options(out IntPtr p);
        delegate IntPtr Option(IntPtr p,int n);
        delegate IntPtr AddOption(IntPtr p,[MarshalAs(UnmanagedType.LPStr)]string key,[MarshalAs(UnmanagedType.LPStr)]string value);
        delegate IntPtr Memory(int allocator,int kind,out IntPtr p);
        delegate IntPtr Tensor(IntPtr info,IntPtr buffer,UIntPtr bytes,[In]long[] shape,UIntPtr rank,int type,out IntPtr value);
        delegate IntPtr Run(IntPtr session,IntPtr options,[In]IntPtr[] names,[In]IntPtr[] values,UIntPtr inputs,
                            [In]IntPtr[] targets,UIntPtr outputs,[In,Out]IntPtr[] result);
        delegate IntPtr Pointer(IntPtr p,out IntPtr value);
        delegate IntPtr Count(IntPtr p,out UIntPtr size);
        delegate IntPtr Kind(IntPtr p,out int type);
        delegate void Release(IntPtr p);
        readonly IntPtr api;
        IntPtr env,info,zh,nli;
        readonly IntPtr[] inputs=new IntPtr[3],vectors=new IntPtr[1],scores=new IntPtr[1];
        readonly Tensor tensor;
        readonly Run run;
        readonly Pointer shape,buffer;
        readonly Count length;
        readonly Kind kind;
        readonly Release releaseValue,releaseShape;
        static T Bind<T>(IntPtr fn) where T:class {
            if(fn==IntPtr.Zero)throw new InvalidDataException("Missing native function.");
            return (T)(object)Marshal.GetDelegateForFunctionPointer(fn,typeof(T));
        }
        T Fn<T>(int index) where T:class {return Bind<T>(Marshal.ReadIntPtr(api,index*IntPtr.Size));}
        void Verify(IntPtr status){
            if(status==IntPtr.Zero)return;
            Fn<Release>(93)(status);
            // Do not surface native error strings that could include file paths.
            throw new InvalidDataException("The local model operation failed.");
        }
        internal LocalOrt(string folder){
            if(!Environment.Is64BitProcess)throw new PlatformNotSupportedException();
            folder=Path.GetFullPath(folder);
            // Only search this verified runtime directory and System32.
            IntPtr lib=LoadLibraryEx(Path.Combine(folder,"onnxruntime.dll"),IntPtr.Zero,0x100|0x800);
            if(lib==IntPtr.Zero)throw new DllNotFoundException("ONNX CPU runtime");
            // Library is process-scoped. The worker exits on idle; ORT must
            // not be manually unloaded while its runtime threads are alive.
            var root=Bind<BaseApi>(GetProcAddress(lib,"OrtGetApiBase"))();
            api=Bind<GetApi>(Marshal.ReadIntPtr(root))(24);
            if(api==IntPtr.Zero)throw new PlatformNotSupportedException();
            tensor=Fn<Tensor>(49);run=Fn<Run>(9);shape=Fn<Pointer>(65);buffer=Fn<Pointer>(51);
            length=Fn<Count>(64);kind=Fn<Kind>(60);releaseValue=Fn<Release>(96);releaseShape=Fn<Release>(99);
            try{
                Verify(Fn<Init>(3)(4,"LensLocal",out env));
                Verify(Fn<One>(6)(env)); // DisableTelemetryEvents
                Verify(Fn<Memory>(69)(0,0,out info));
                inputs[0]=Marshal.StringToHGlobalAnsi("input_ids");
                inputs[1]=Marshal.StringToHGlobalAnsi("attention_mask");
                inputs[2]=Marshal.StringToHGlobalAnsi("token_type_ids");
                vectors[0]=Marshal.StringToHGlobalAnsi("last_hidden_state");
                scores[0]=Marshal.StringToHGlobalAnsi("logits");
                Open(Path.Combine(folder,"zh-int8.onnx"),out zh);
            }catch{Dispose();throw;}
        }
        void Open(string path,out IntPtr session){
            IntPtr opts=IntPtr.Zero;
            try{
                Verify(Fn<Options>(10)(out opts));
                Verify(Fn<Option>(24)(opts,1));Verify(Fn<Option>(25)(opts,1));
                Verify(Fn<One>(17)(opts));Verify(Fn<One>(19)(opts));
                Verify(Fn<AddOption>(130)(opts,"session.intra_op.allow_spinning","0"));
                Verify(Fn<AddOption>(130)(opts,"session.inter_op.allow_spinning","0"));
                Verify(Fn<Session>(7)(env,Path.GetFullPath(path),opts,out session));
            }finally{if(opts!=IntPtr.Zero)Fn<Release>(100)(opts);}
        }
        internal void EnableInference(string folder){
            if(nli==IntPtr.Zero)Open(Path.Combine(folder,"nli-int8.onnx"),out nli);
        }
        internal float[] Evaluate(int[] ids,bool pair){
            if(ids==null||ids.Length<2||ids.Length>256||(pair?nli:zh)==IntPtr.Zero)throw new ArgumentException();
            int count=pair?2:3;
            var dims=new long[]{1,ids.Length};
            var handles=new GCHandle[count];
            var values=new IntPtr[count];
            var output=new IntPtr[1];
            IntPtr description=IntPtr.Zero;
            try{
                for(int t=0;t<count;t++){
                    long[] data=new long[ids.Length];
                    for(int i=0;i<data.Length;i++)data[i]=t==0?ids[i]:t==1?1:0;
                    handles[t]=GCHandle.Alloc(data,GCHandleType.Pinned);
                    Verify(tensor(info,handles[t].AddrOfPinnedObject(),(UIntPtr)(uint)(data.Length*8),dims,(UIntPtr)2,7,out values[t]));
                }
                Verify(run(pair?nli:zh,IntPtr.Zero,inputs,values,(UIntPtr)(uint)count,pair?scores:vectors,(UIntPtr)1,output));
                Verify(shape(output[0],out description));
                UIntPtr total;int dtype;IntPtr ptr;
                Verify(length(description,out total));Verify(kind(description,out dtype));
                if(dtype!=1||total.ToUInt64()!=(ulong)(pair?3:512*ids.Length))throw new InvalidDataException();
                Verify(buffer(output[0],out ptr));
                var result=new float[pair?3:512]; // CLS for BGE; three logits for XNLI
                Marshal.Copy(ptr,result,0,result.Length);
                if(result.Any(x=>Single.IsNaN(x)||Single.IsInfinity(x)))throw new InvalidDataException();
                return result;
            }finally{
                if(description!=IntPtr.Zero)releaseShape(description);
                if(output[0]!=IntPtr.Zero)releaseValue(output[0]);
                for(int t=0;t<count;t++){
                    if(values[t]!=IntPtr.Zero)releaseValue(values[t]);
                    if(handles[t].IsAllocated)handles[t].Free();
                }
            }
        }
        void Free(ref IntPtr resource,int slot){
            if(resource!=IntPtr.Zero){Fn<Release>(slot)(resource);resource=IntPtr.Zero;}
        }
        public void Dispose(){
            Free(ref nli,95);Free(ref zh,95);Free(ref info,94);Free(ref env,92);
            foreach(var names in new[]{inputs,vectors,scores})for(int i=0;i<names.Length;i++){
                if(names[i]!=IntPtr.Zero){Marshal.FreeHGlobal(names[i]);names[i]=IntPtr.Zero;}
            }
        }
    }
}
