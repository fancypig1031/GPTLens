using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lens {
    // Each channel can contribute at most once. Two fields in one response
    // are correlated, not independent votes. Ranks control display precedence.
    internal sealed class Identity {
        public const int EventRank=68;
        internal sealed class Hint {
            public string Channel,Field,Value;
            public int Rank;
        }
        readonly List<Hint> hints=new List<Hint>();
        internal Hint[] SavedHints(){
            return hints.Select(h=>new Hint{Channel=h.Channel,Rank=h.Rank,Value=h.Value,
                Field=h.Channel=="response"?"响应字段":h.Channel=="event"?"最终消息事件":
                    h.Channel=="route"?"路由终点":h.Channel=="label"?"回复旁的使用标记":"页面标记"}).ToArray();
        }
        public string From="",To="",Requested="",RouteKind="";
        public bool Fallback;
        public Identity Copy(){
            var i=new Identity{From=From,To=To,Requested=Requested,RouteKind=RouteKind,Fallback=Fallback};
            i.hints.AddRange(hints);return i;
        }
        public void Supplement(Identity old){
            if(Requested=="")Request(old.Requested);
            if(RouteKind==""&&old.RouteKind!="")Route(old.From,old.To,old.Fallback);
            else if(RouteKind!=""&&old.RouteKind!="")Route(From!=""?From:old.From,To!=""?To:old.To,old.Fallback);
            foreach(var hint in old.hints){
                if(!hints.Any(h=>h.Channel==hint.Channel&&h.Field==hint.Field))
                    Add(hint.Channel,hint.Field,hint.Value,hint.Rank);
            }
        }
        public bool ResponseField {get{return hints.Any(h=>h.Channel=="response");}}
        public static string Model(string value){
            var s=Data.CleanModel(value);return Data.Key(s)=="auto"?"":s;
        }
        public void Add(string channel,string field,string value,int rank){
            value=Model(value);
            if(value==""||hints.Any(x=>x.Channel==channel&&x.Field==field&&Data.Key(x.Value)==Data.Key(value)))return;
            if(hints.Count>=18)return;
            hints.Add(new Hint{Channel=channel,Field=field,Value=value,Rank=rank});
        }
        public void Request(string name){
            var value=Model(name);if(value!="")Requested=value;
        }
        public void Route(string from,string to,bool fallback){
            string a=Model(from),b=Model(to);
            if(a!=""&&From=="")From=a;
            if(b!=""){To=b;hints.RemoveAll(h=>h.Channel=="route");Add("route","路由终点",b,78);}
            Fallback|=fallback;
            RouteKind=Fallback?"明确回退":"路由变化";
        }
        public void Fields(Dictionary<string,object> obj,string name,bool modelIsReply=true){
            if(obj==null)return;
            Add("response",name+".actual_model",obj.Str("actual_model"),99);
            Add("response",name+".model_id",obj.Str("model_id"),97);
            Add("response",name+".model_slug",obj.Str("model_slug"),95);
            if(modelIsReply)Add("response",name+".model",obj.Str("model"),93);
            Request(obj.Str("requested_model"));
            Request(obj.Str("requested_model_slug"));
            var route=obj.Obj("routing");
            string from=route.Str("from_model"),to=route.Str("to_model");
            if(from=="")from=obj.Str("routed_from_model");
            if(to=="")to=obj.Str("routed_to_model");
            bool fallback=IsFallback(route.Str("reason"))||IsFallback(obj.Str("fallback_reason"))||true.Equals(obj.Get("is_fallback"))||true.Equals(route.Get("is_fallback"));
            if(Model(from)!=""||Model(to)!=""||fallback)Route(from,to,fallback);
        }
        public static bool IsFallback(string s){
            return Regex.IsMatch(s??"", @"^(?:model[_ -]?)?fallback(?:[_ -](?:model|capacity|quota|limit|rate_limit|unavailable))?$",RegexOptions.IgnoreCase);
        }
        // A final-message event identifies the reply more specifically than
        // an intermediate reroute. Keep the route as separate evidence.
        public Hint Best {get{
            bool hasFinal=ExactTrace;
            return hints.Where(h=>!hasFinal||h.Channel!="route").OrderByDescending(h=>h.Rank).FirstOrDefault();
        }}
        public bool ExactTrace {get{return hints.Any(h=>h.Channel=="event");}}
        public bool Conflict {get{return hints.Select(h=>Data.Key(h.Value)).Distinct().Count()>1;}}
        public string[] OtherModels {get{
            var best=Best;
            if(best==null)return new string[0];
            return hints.Where(h=>h.Channel!="route"&&Data.Key(h.Value)!=Data.Key(best.Value))
                .OrderByDescending(h=>h.Rank).GroupBy(h=>Data.Key(h.Value)).Select(g=>g.First().Value).ToArray();
        }}
        public bool RouteConflict {get{return To!=""&&Best!=null&&Data.Key(To)!=Data.Key(Best.Value);}}
        public string RouteText {
            get{
                if(RouteKind=="")return "未见明确路由事件";
                return RouteKind+"  ·  "+(From!=""?From:"未知")+" → "+(To!=""?To:"未知");
            }
        }
        public string Describe(){
            var lines=hints.OrderByDescending(h=>h.Rank).Select(h=>h.Field+"  ·  "+h.Value).ToList();
            if(Requested!="")lines.Add("请求字段  ·  "+Requested);
            lines.Add(RouteText);
            if(Conflict)lines.Add("不同来源的型号不一致，可能是别名或路由变化，已降低置信度。");
            return String.Join("\n",lines);
        }
        public int Score(string selection){
            var best=Best;
            if(best==null)return 0;
            int agree=hints.Where(x=>Data.Key(x.Value)==Data.Key(best.Value)).Select(x=>x.Channel).Distinct().Count();
            int conflicts=hints.Where(x=>Data.Key(x.Value)!=Data.Key(best.Value)).Select(x=>x.Channel).Distinct().Count();
            double direct=best.Rank/100.0;
            // Configuration is weak corroboration only. It cannot establish an ID.
            double match=Data.Key(selection)==Data.Key(best.Value)?0.08:0;
            double support=1-(1-direct)*Math.Pow(.6,agree-1)*(1-match);
            return Math.Min(99,(int)Math.Round(100*support*Math.Pow(.68,conflicts)));
        }
        public void Resolve(Report r){
            if(Requested!=""&&r.Selection=="")r.Selection=Requested;
            var best=Best;
            if(best!=null){
                r.Model=best.Value;r.Evidence=best.Field;r.Strength=best.Rank>=85?3:2;
            }else{
                r.Model="";r.Strength=Model(r.Selection)!=""?1:0;
                if(r.Strength==0)r.Evidence=r.Selection!=""?"自动选择 · 实际模型未知":"无单条模型标记";
            }
            r.Fallback|=Fallback;
        }
    }
}
