using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;

namespace Lens {
    internal sealed partial class LocalJudge : IDisposable {
        readonly LocalOrt ort;
        readonly LocalTokens tokens;
        readonly bool full;
        readonly ModelPack depot;
        readonly IDisposable guard;
        IDisposable second;
        internal LocalJudge(ModelPack pack,bool dual){
            depot=pack;full=dual;guard=pack.LockModel(false);
            try{tokens=new LocalTokens(pack.Folder,false);ort=new LocalOrt(pack.Folder);}
            catch{guard.Dispose();throw;}
        }
        public void Dispose(){ort.Dispose();if(second!=null)second.Dispose();guard.Dispose();}

        static readonly Regex noise=LocalText.Re(@"(?s)\x60{3}.*?\x60{3}|\]\([^\r\n)]{1,800}\)|(?:https?://|file:///|[a-z]:[/\\])[^\s()（）。，\r\n]{1,600}|[\x60*#>]+");
        static readonly Regex boundary=LocalText.Re(@"[。！!；;\r\n]+|(?<=[?？])\s*|(?<=\.)\s+");
        static readonly Regex more=LocalText.Re(@"[，,](?=(?:也要|同时|还要|另外|以及|然后|再|最后|并|还需|需要|请|不要|注意|包括|分别|比较|列出|解释|给出|说明|分析|检查|能否|怎么|如何|[一二三四五六七八九十\d][、.）)]))|(?:以及|并且|同时还要|另外还要|然后再)");
        static readonly Regex trim=LocalText.Re(@"^\s*(?:[-•]+|[0-9]{1,2}[、.）)]|(?:问题|要求|任务)[:：]|请你|请帮我|帮我)\s*");
        static readonly Regex plain=LocalText.Re(@"[^\p{L}\p{Nd}]+");
        static readonly Regex terms=LocalText.Re(@"[a-z][a-z0-9_+-]{2,40}|[\u4e00-\u9fff]{2,}");
        static readonly Regex nonAssertion=LocalText.Re(@"[?？]|请问|请你|帮我|能不能|如何|是否|如果|假如|例如|比如|举例|假设|希望|预计|计划|建议|之前|此前|原来|过去|曾经|以后|未来|现在|当时|前提|假定|可能|据说|^(?:请|问题|任务|要求)|\b(?:if|would|might|could|suppose|example|expected|formerly|previously|before|after)\b");
        static readonly Regex opposite=LocalText.Re(@"(?:不能|不再|不会|不是|没有|并未|无法|尚未|不可|未能|失败|未通过|不支持|禁止|拒绝|不允许|不要求|不需要|无需|不对外|不开放|不免费|需要付费|收费|\b(?:not|never|failed|no)\b)");
        static readonly Regex digits=LocalText.Re(@"[0-9]+(?:[.][0-9]+)?%?");
        static readonly HashSet<string> common=new HashSet<string>(
            ("需要 一个 一下 请你 请帮 帮我 这个 这些 这样 怎么 如何 什么 有没有 是否 可以 能够 还有 现在 最近 然后 还是 那就 觉得 主要 比如 进行 时候 其他 之前 一些 问题 给我 已经 确认 上次 以后 直接 回复 回答 结果 功能 项目 按照 上面 你的 我的 你说 说的 工作 方案 因为 同时 继续 目前 完成 这里 这次 那个 都要 一起 出来 最好 先做 做好 做到 的话 实际 简单 再次 更多 发现 代码 文件 用户 版本 分析 说明 解释 要求 数据 the and for are you that what how your with this please").Split(' '));
        static string Flat(string s){return plain.Replace(s,"").ToLowerInvariant();}
        static string[] Split(string s,bool question,int limit,out bool clipped,string[] anchors=null){
            clipped=false;
            var result=new List<string>();
            var seen=new HashSet<string>();
            foreach(string entry in boundary.Split(noise.Replace(s," "))){
                foreach(string raw in question?more.Split(entry):new[]{entry}){
                    var t=trim.Replace(raw,"").Trim();
                    if(t.Length<3||Flat(t).Length<3)continue;
                    if(t.Length>160){clipped=true;t=LocalText.Cut(t,159)+"…";}
                    if(seen.Add(t))result.Add(t);
                }
            }
            if(result.Count<=limit)return result.ToArray();
            clipped=true;
            // For ordinary questions, sample evenly. Selecting passages by
            // matching the question first can bias the relevance check.
            if(anchors==null||anchors.Length==0)
                return Enumerable.Range(0,limit).Select(i=>result[(result.Count-1)*i/(limit-1)]).ToArray();
            // With an explicit reference, also reserve a few slots for
            // candidate claims in the middle of a long response.
            var selected=new HashSet<int>{0,result.Count-1};
            if(anchors!=null&&anchors.Length>0){
                var keys=result.Select(Keywords).ToArray();
                foreach(string anchor in anchors){
                    var terms=Keywords(anchor);int best=-1;double top=0;
                    if(terms.Count==0)continue;
                    for(int i=0;i<result.Count;i++){
                        var overlap=keys[i].Count(terms.Contains);
                        if(overlap==0||Flat(result[i])==Flat(anchor))continue;
                        double value=overlap/Math.Sqrt(6+keys[i].Count);
                        if(value>top){top=value;best=i;}
                    }
                    if(best>=0)selected.Add(best);
                    if(selected.Count>=limit)break;
                }
            }
            // Place each remaining sample at the center of the largest gap.
            while(selected.Count<limit){
                int last=0,gap=1,mid=-1;
                foreach(var next in selected.OrderBy(i=>i)){
                    if(next-last>gap){gap=next-last;mid=last+gap/2;}
                    last=next;
                }
                if(mid<0)break;
                selected.Add(mid);
            }
            return selected.OrderBy(i=>i).Select(i=>result[i]).ToArray();
        }
        static HashSet<string> Keywords(string text){
            var ws=new HashSet<string>();
            foreach(Match m in terms.Matches(text.ToLowerInvariant())){
                if(m.Value[0]<0x4e00){if(!common.Contains(m.Value))ws.Add(m.Value);continue;}
                for(int i=0;i+2<=m.Length;i++){
                    string term=m.Value.Substring(i,2);if(!common.Contains(term))ws.Add(term);
                }
            }
            return ws;
        }
        sealed class Passage {
            internal string Text,Key;
            internal HashSet<string> Words;
            internal float[] Vector;
        }
        Passage Encode(string s){
            int[] ids=tokens.Chinese(s,176);
            if(ids.Length<=3||ids.Count(i=>i==100)*2>=ids.Length-2)return null;
            var vec=ort.Evaluate(ids,false);
            var len=Math.Sqrt(vec.Sum(x=>(double)x*x));
            if(len<1e-8)return null;
            for(int i=0;i<vec.Length;i++)vec[i]=(float)(vec[i]/len);
            return new Passage{Text=s,Key=Flat(s),Words=Keywords(s),Vector=vec};
        }
        static double Dot(Passage a,Passage b){
            double sum=0;for(int i=0;i<a.Vector.Length;i++)sum+=a.Vector[i]*b.Vector[i];return sum;
        }
        int evaluations;
        double[] Infer(string a,string b){
            evaluations++;
            // Most answers do not contain a comparable pair. Even in full
            // mode, defer reading and mapping both XNLI files until needed.
            if(!full)throw new InvalidOperationException();
            if(second==null){
                second=depot.LockModel(true);
                tokens.EnableInference(depot.Folder);
                ort.EnableInference(depot.Folder);
            }
            var y=ort.Evaluate(tokens.Pair(a,b),true);
            var m=y.Max();var e=y.Select(x=>Math.Exp(x-m)).ToArray();double z=e.Sum();
            return e.Select(x=>x/z).ToArray();
        }
        static bool ExactNumbers(string a,string b){
            return digits.Matches(a).Cast<Match>().Select(m=>m.Value).SequenceEqual(digits.Matches(b).Cast<Match>().Select(m=>m.Value));
        }
        static bool Statement(Passage p){return (p.Key.Length>=6||p.Key.Length>=4&&(p.Key.EndsWith("免费")||p.Key.EndsWith("收费")))&&p.Text.Length<=120&&!nonAssertion.IsMatch(p.Text)&&!p.Text.Contains("…");}
        bool Supports(Passage reference,Passage line,double[] forward){
            // Require agreement in both directions AND a sharply different
            // prediction for a controlled negation of the proposed claim.
            if(forward[0]<.70||forward[2]>.12||line.Key.Contains(reference.Key)||reference.Key.Contains(line.Key)||
                reference.Words.Intersect(line.Words).Count()<2||opposite.IsMatch(reference.Text))return false;
            var control=LocalPolarity.Counterclaim(line.Text);
            if(control==""||!ExactNumbers(control,reference.Text))return false;
            var reverse=Infer(line.Text,reference.Text);
            if(reverse[0]<.60||reverse[2]>.15)return false;
            var inverted=Infer(reference.Text,control);
            return inverted[2]>=.86&&inverted[0]<=.07;
        }
        // The best cosine alone often picks generic sentences shared by
        // neighboring turns. Blend it with coverage of non-boilerplate
        // terms. This is a retrieval score, never a confidence percentage.
        static double Relevance(Passage ask,Passage line){
            if(line.Key.Length<5||ask.Key.Contains(line.Key)||
                line.Key.Contains(ask.Key)&&line.Key.Length<ask.Key.Length+6)return 0;
            double similarity=Dot(ask,line);
            int shared=ask.Words.Count(line.Words.Contains);
            if(similarity<.56||shared==0&&similarity<.83)return 0;
            return .75*similarity+.17*shared/ask.Words.Count+.08*Math.Min(1,shared/3.0)-(line.Key.Length<10?.025:0);
        }
        void CompareMaterial(Passage[] source,Passage[] answer,LocalReading r){
            var used=new HashSet<Passage>();
            foreach(var line in answer.Where(Statement)){
                var eligible=source.Where(s=>Statement(s)&&s.Key!=line.Key&&!used.Contains(s)&&
                    ExactNumbers(s.Text,line.Text)).ToArray();
                var reference=eligible.FirstOrDefault(s=>LocalPolarity.Opposed(s.Text,line.Text));
                bool inverse=reference!=null;
                if(!inverse)reference=eligible.Where(s=>s.Words.Overlaps(line.Words)&&LocalPolarity.SameScope(s.Text,line.Text)&&
                    Dot(s,line)>=.61).OrderByDescending(s=>Dot(s,line)).FirstOrDefault();
                if(reference==null)continue;
                used.Add(reference);
                r.Compared++;
                if(inverse)r.Conflict++;
                else{
                    var pred=Infer(reference.Text,line.Text);
                    bool differs=opposite.IsMatch(reference.Text)!=opposite.IsMatch(line.Text);
                    if(pred[2]>=.84&&differs&&Infer(line.Text,reference.Text)[2]>=.65)r.Conflict++;
                    else if(!differs&&Supports(reference,line,pred))r.Supported++;
                }
                if(r.Compared==3)break;
            }
        }
        void CompareStatements(Passage[] answer,LocalReading r){
            for(int i=0;i<answer.Length;i++)for(int j=i+1;j<answer.Length;j++){
                var a=answer[i];var b=answer[j];
                if(!Statement(a)||!Statement(b)||a.Key==b.Key||!ExactNumbers(a.Text,b.Text))continue;
                bool inverse=LocalPolarity.Opposed(a.Text,b.Text);
                if(!inverse&&(!LocalPolarity.SameScope(a.Text,b.Text)||Dot(a,b)<.64||
                    a.Words.Intersect(b.Words).Count()<2||opposite.IsMatch(a.Text)==opposite.IsMatch(b.Text)))continue;
                r.InternalChecks++;
                if(inverse||Infer(a.Text,b.Text)[2]>=.86&&Infer(b.Text,a.Text)[2]>=.80)r.InternalConflict++;
                if(r.InternalChecks>=2)return;
            }
        }
        internal LocalReading Read(string question,string answer,bool clipped,int inherited=0,string focus="",ExcerptPair[] sources=null){
            evaluations=0;
            if(String.IsNullOrWhiteSpace(question)||String.IsNullOrWhiteSpace(answer)||question.Length>8192||answer.Length>12000)return null;
            string goal;var material=LocalText.Source(question,out goal);
            bool gClip,aClip,sClip;
            var goals=Split(goal,true,4,out gClip);
            bool natural=full&&material.Length==0&&NaturalStatements(question,out material);
            var references=Split(material,false,4,out sClip);
            var lines=Split(answer,false,full&&references.Length>0?10:8,out aClip,full?references:null);
            var r=new LocalReading{Mode=full?2:1,Natural=natural,Clipped=clipped||gClip||aClip||sClip};
            var q=Flat(goal);
            bool quoted=LocalText.QuotedTask(question);
            if(!quoted&&full&&sources!=null){CheckCitations(sources,r);r.Inferences=evaluations;}
            if(!quoted&&q.Length>=3&&Flat(answer)==q){r.Copied=true;return r;}
            LocalDirectives.Check(goal,answer,inherited,r);
            lines=lines.Where(l=>!goals.Any(g=>Flat(g)==Flat(l))).ToArray();
            if(lines.Length==0||goals.Length==0&&references.Length==0&&String.IsNullOrEmpty(focus))return r.Required!=0||r.CitedPairs>0?r:null;
            var replies=lines.Select(Encode).Where(v=>v!=null).ToArray();
            if(replies.Length==0)return r.Required!=0||r.CitedPairs>0?r:null;
            if(!String.IsNullOrEmpty(focus)&&focus.Length<=136){
                var hint=Encode(focus);
                if(hint!=null&&hint.Words.Count>1&&replies.Any(p=>Relevance(hint,p)>=.67&&hint.Words.Intersect(p.Words).Count()>=2))r.Focal=1;
            }
            var tasks=new List<Passage>();
            var credited=new HashSet<Passage>();
            foreach(var target in goals){
                var ask=Encode(target);
                if(ask==null||ask.Words.Count==0||tasks.Any(prev=>Dot(prev,ask)>.91))continue;
                tasks.Add(ask);r.Goals++;
                var top=replies.Select(line=>new{Line=line,Score=Relevance(ask,line)})
                    .OrderByDescending(p=>p.Score).FirstOrDefault();
                if(top==null||top.Score<.62)continue;
                r.Hits++;
                // Matching a topic never certifies the facts or that the
                // request was completed. A repeated passage counts only once.
                if(ask.Words.Count(top.Line.Words.Contains)>=2&&top.Line.Key.Length>=12&&
                    Dot(ask,top.Line)>=.63&&credited.Add(top.Line))r.Grounded++;
            }
            if(full&&!quoted){
                if(references.Length>0&&!Regex.IsMatch(goal,@"假设|更正|纠正|改为|修改|调整|模拟|替换|假如|创作|续写"))
                    CompareMaterial(references.Select(Encode).Where(p=>p!=null).ToArray(),replies,r);
                CompareStatements(replies,r);
                RecheckClaims(answer,replies,r);
                r.Inferences=evaluations;
            }
            return r.Goals+r.Compared+r.InternalChecks+r.Rechecked+r.Focal+r.CitedPairs>0||r.Required!=0?r:null;
        }
    }
}
