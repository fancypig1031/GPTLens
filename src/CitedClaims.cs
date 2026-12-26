using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    internal sealed partial class LocalJudge {
        static string Bundle(string focus,ExcerptPair[] pairs){
            return (focus??"")+(pairs==null?"":"\n"+String.Join("\n",pairs.Where(z=>z!=null).Take(2).Select(z=>z.Source+"\n"+z.Claim)));
        }
        internal static string Stamp(string focus,ExcerptPair[] pairs){return Data.Hash(Bundle(focus,pairs));}
        // Actual cited passage and nearby claim. Use the raw NLI confidence
        // solely as a filter. Scope, numeric agreement, both directions and
        // a negative counterclaim are needed before awarding support.
        void CheckCitations(ExcerptPair[] pairs,LocalReading r){
            if(!full||pairs==null)return;
            foreach(var p in pairs.Take(2)){
                if(p==null||String.IsNullOrWhiteSpace(p.Claim)||String.IsNullOrWhiteSpace(p.Source)||p.Source.Length>200||p.Claim.Length>180||
                   p.Claim==p.Source||p.Claim.Contains("…")||p.Source.Contains("…"))continue;
                var y=Infer(p.Source,p.Claim);r.CitedPairs++;
                bool inverse=LocalPolarity.Opposed(p.Source,p.Claim);
                if(!inverse&&y[0]<.70&&y[2]<.84)continue;
                if(!ExactNumbers(p.Source,p.Claim)||!LocalPolarity.SameScope(p.Source,p.Claim)||
                    CertainChange.IsMatch(p.Source)||CertainChange.IsMatch(p.Claim))continue;
                var s=Encode(p.Source);var c=Encode(p.Claim);
                if(s==null||c==null||!Statement(s)||!Statement(c)||s.Key==c.Key||!inverse&&Dot(s,c)<.61)continue;
                bool flip=opposite.IsMatch(p.Source)!=opposite.IsMatch(p.Claim);
                if(inverse||y[2]>=.84&&flip&&Infer(p.Claim,p.Source)[2]>=.65)r.CitedConflict++;
                else if(!flip&&Supports(s,c,y))r.CitedAgreement++;
            }
        }
    }
}
