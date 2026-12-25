using System;
using System.Collections.Generic;
using System.Linq;

namespace Lens {
    // Only a request from this same thread and turn can supplement its next
    // counter. No response text or raw identifiers are retained.
    internal sealed class QuotaReceipt {
        public string Model,Key;
        public long Input,Cache,Output;
        public DateTime At;
        public static QuotaReceipt Parse(Dictionary<string,object> payload,string session,string turn,DateTime at){
            if(turn==""||payload.Str("turn_id")!=turn||payload.Str("thread_id")!=session||
                (payload.Str("session_id")!=""&&payload.Str("session_id")!=session))return null;
            string response=payload.Str("response_id"),model=Data.CleanModel(payload.Str("model"));
            if(response==""||response.Length>256||model=="")return null;
            var u=payload.Obj("usage");
            long input=Metrics.Num(u,"input_tokens"),cache=Metrics.Num(u,"cached_input_tokens"),output=Metrics.Num(u,"output_tokens");
            if(cache<0||cache>input||output<0||input+output<=0||input+output!=Metrics.Num(u,"total_tokens"))return null;
            return new QuotaReceipt{Key=Data.Hash(response),Model=model,At=at,Input=input,Cache=cache,Output=output};
        }
        public bool Matches(DateTime at,long input,long cache,long output,long total,long previous){
            if(at<At||(at-At).TotalMinutes>3)return false;
            if(input==0&&cache==0&&output==0&&previous>=0&&total==previous)
                return (at-At).TotalSeconds<=10;
            return Input==input&&Cache==cache&&Output==output&&
                (previous<0||total<0||total==previous||total-previous==Input+Output);
        }
    }

    // Two consecutive meter changes form ONE observation regardless of the
    // meter's increment. Keep absolute token counts for the device ledger.
    internal sealed class QuotaStep {
        public double Start,End,Work,Raw,Input,Cache;
        public double Span {get{return End-Start;}}
        public double RawRate {get{return Raw/Span;}}
        public double Rate {get{return Work/Span;}}
        public int Calls,Run;
        public DateTime From,To;
        public string Model,Tier;
        public bool Outlier;
    }

    internal sealed class StepMeter {
        public readonly List<QuotaStep> Points=new List<QuotaStep>();
        public int Interrupted;
        public bool PendingGap;
        double edge=-1;
        bool mixed;
        QuotaStep current;
        public void Reset(){
            Points.Clear();Interrupted=0;PendingGap=false;Break(false);
        }
        public void Break(bool missing){
            if(missing){Interrupted++;PendingGap=true;}
            edge=-1;current=null;
        }
        public void Add(QuotaPoint row,double used,bool rising,int run){
            if(current!=null){
                if(row.Work<0)mixed=true;
                if(row.Work>0){
                    if(current.Calls==0){current.Model=row.Model;current.Tier=row.Tier;}
                    if(current.Model!=row.Model||current.Tier!=row.Tier)mixed=true;
                    current.Work+=row.Work;current.Raw+=row.Raw;
                    current.Input+=row.Input;current.Cache+=row.Cache;current.Calls++;
                }
            }
            if(!rising)return;
            if(current!=null){
                var span=used-edge;
                // A 0.5% debit and a 3% debit are each one sample. At 100%
                // the meter is clipped, so the final debit is not observable.
                if(!mixed&&current.Calls>0&&span>=.000001&&used<100){
                    current.To=row.State.At;current.Start=edge;current.End=used;current.Run=run;
                    Points.Add(current);PendingGap=false;
                }else if(used<100){Interrupted++;PendingGap=true;}
            }
            edge=used;mixed=false;current=new QuotaStep{From=row.State.At};
        }
    }

    internal sealed class QuotaEstimate {
        public string Model="",Tier="";
        public int Interrupted;
        public double Weighted,Raw,Input,Cache;
        public QuotaStep[] Points=new QuotaStep[0];
        public double PerPoint,EquivalentPoint,Scatter;
        public bool RecentOnly;
        public double RecordedRaw,RecordedEquivalent;
        public int RecordedCalls;
        public int UsedPoints;
        public bool Single {get{return UsedPoints>=3;}}
        public bool Wide {get{return Single&&Scatter>.18;}}
        public bool Ready {get{return Single;}}
        public double RawTotal {get{return Single?100*PerPoint:0;}}
        public double EquivalentTotal {get{return Single?100*EquivalentPoint:0;}}
        public double CacheRate {get{return Input>0?Cache*100/Input:-1;}}
        public double Remaining(double left,bool weighted){
            return (weighted?EquivalentTotal:RawTotal)*(left/100.0);
        }
        public bool Comparable(string plan,int minutes){
            return Points.Length>0&&PeerReport.Supported(plan,minutes)&&Model=="gpt-6.3-astra"&&
                (Tier==""||Tier=="default"||Tier=="standard");
        }
        // Do not freeze the old capacity after a corroborated change. A short
        // verified interval gets its own projection. Leave history immutable.
        public QuotaEstimate Rebase(DateTime start,DateTime end){
            var subset=Points.Where(x=>x.From>=start&&x.To<=end).ToArray();
            if(subset.Length<3)return this;
            var updated=(QuotaEstimate)MemberwiseClone();
            updated.RecentOnly=true;
            updated.Typical(subset);
            return updated;
        }
        void Typical(QuotaStep[] keep){
            UsedPoints=keep.Length;
            PerPoint=Baseline.Median(keep.Select(p=>p.RawRate));
            EquivalentPoint=Baseline.Median(keep.Select(p=>p.Rate));
            Scatter=Baseline.Median(keep.Select(p=>Math.Abs(p.Rate-EquivalentPoint)))/EquivalentPoint;
        }
        public void Measure(StepMeter meter,double reference){
            Interrupted=meter.Interrupted;
            Points=meter.Points.Where(p=>p.Model==Model&&p.Tier==Tier).ToArray();
            foreach(var p in Points){Raw+=p.Raw;Weighted+=p.Work;Input+=p.Input;Cache+=p.Cache;}
            if(Points.Length<3)return;
            // Compare cost-adjusted work before examining raw volumes. Cache
            // hit rates alone can move raw counts by an order of magnitude.
            double center=reference>0?reference:Baseline.Median(Points.Select(p=>p.Rate));
            double mad=Baseline.Median(Points.Select(p=>Math.Abs(p.Rate-center)));
            double band=Math.Min(.45,Math.Max(.25,3*1.4826*mad/center));
            if(reference>0)band=.30;
            foreach(var point in Points)point.Outlier=Math.Abs(point.Rate-center)>center*band;
            var keep=Points.Where(p=>!p.Outlier).ToArray();
            if(keep.Length<3)return;
            Typical(keep);
        }
    }
}
