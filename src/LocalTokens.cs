using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Lens {
    // The two vocabularies are tied to the pinned model hashes. No Python or
    // separate tokenization service is needed on the user's computer.
    internal sealed class LocalTokens {
        readonly Dictionary<string,int> chinese=new Dictionary<string,int>(22000,StringComparer.Ordinal);
        struct Piece { internal int Id;internal double Score; }
        Dictionary<string,Piece> lex;
        int longest;
        internal LocalTokens(string dir,bool full){
            int id=0;
            foreach(var entry in File.ReadLines(Path.Combine(dir,"zh-vocab.txt"),Encoding.UTF8))chinese[entry]=id++;
            if(chinese["[CLS]"]!=101||chinese["[SEP]"]!=102||chinese["[UNK]"]!=100)throw new InvalidDataException();
            if(full)EnableInference(dir);
        }
        internal void EnableInference(string dir){
            if(lex!=null)return;
            lex=new Dictionary<string,Piece>(250002,StringComparer.Ordinal);
            // Stream the fixed Unigram vocabulary. A generic JSON tree for
            // 250k rows costs more memory than the inference model itself.
            using(var file=File.OpenText(Path.Combine(dir,"nli-tokenizer.json"))){
                string line;
                while((line=file.ReadLine())!=null&&!line.TrimStart().StartsWith("\"vocab\": [",StringComparison.Ordinal)){}
                var json=new JavaScriptSerializer();
                int index=0;
                while((line=file.ReadLine())!=null&&line.Trim()=="["){
                    var raw=file.ReadLine().Trim();
                    var score=Double.Parse(file.ReadLine().Trim(),CultureInfo.InvariantCulture);
                    var close=file.ReadLine().Trim();
                    if(!raw.EndsWith("\",")||raw[0]!='"'||!close.StartsWith("]"))throw new InvalidDataException();
                    string word=raw.IndexOf('\\')<0?raw.Substring(1,raw.Length-3):json.Deserialize<string>(raw.Substring(0,raw.Length-1));
                    if(index>=4&&index<250001){
                        longest=Math.Max(longest,word.Length);
                        lex[word]=new Piece{Id=index,Score=score};
                    }
                    index++;
                }
                if(index!=250002||lex["▁"].Id!=6||longest>256)throw new InvalidDataException();
            }
        }
        static bool Ideograph(int c){
            return c>=0x4e00&&c<=0x9fff||c>=0x3400&&c<=0x4dbf||c>=0xf900&&c<=0xfaff||
                c>=0x20000&&c<=0x2ceaf||c>=0x2f800&&c<=0x2fa1f;
        }
        static bool Special(char c){
            return (c>=33&&c<=47)||(c>=58&&c<=64)||(c>=91&&c<=96)||(c>=123&&c<=126)||Char.IsPunctuation(c);
        }
        void Word(string s,List<int> ids){
            int start=ids.Count;
            if(s.Length>100){ids.Add(100);return;}
            for(int i=0;i<s.Length;){
                int id=0,j=s.Length;
                for(;j>i;j--)if(chinese.TryGetValue((i>0?"##":"")+s.Substring(i,j-i),out id))break;
                if(j==i){ids.RemoveRange(start,ids.Count-start);ids.Add(100);return;}
                ids.Add(id);i=j;
            }
        }
        internal int[] Chinese(string text,int limit=160){
            var ids=new List<int>(limit+8){101};
            var word=new StringBuilder();
            for(int i=0;i<text.Length&&ids.Count<limit-1;i++){
                char c=text[i];int len=Char.IsSurrogatePair(text,i)?2:1;
                if(len==1&&Char.IsSurrogate(c))continue;
                int scalar=len==1?c:Char.ConvertToUtf32(text,i);
                bool space=Char.IsWhiteSpace(c);
                if(!space&&(c==0xfffd||Char.IsControl(c)||Char.GetUnicodeCategory(c)==UnicodeCategory.Format))continue;
                if(space||Ideograph(scalar)||Special(c)){
                    if(word.Length!=0){Word(word.ToString(),ids);word.Clear();}
                    if(!space)Word(text.Substring(i,len),ids);
                }else word.Append(text,i,len);
                i+=len-1;
            }
            if(word.Length!=0)Word(word.ToString(),ids);
            if(ids.Count>limit-1)ids.RemoveRange(limit-1,ids.Count-(limit-1));
            ids.Add(102);return ids.ToArray();
        }
        // SentencePiece unigram Viterbi path, with a single unknown token
        // per run. NFKC handles the common Chinese/fullwidth forms. Text is
        // bounded and never persisted. Full Unicode parity is not assumed.
        void Best(string word,List<int> ids){
            int n=word.Length;
            var from=new int[n+1];var token=new int[n+1];
            var score=new double[n+1];
            for(int j=1;j<=n;j++)score[j]=Double.NegativeInfinity;
            for(int i=0;i<n;i++){
                if(Double.IsNegativeInfinity(score[i]))continue;
                int first=Char.IsSurrogatePair(word,i)?2:1;
                bool single=false;
                for(int len=first;len<=longest&&i+len<=n;len++){
                    Piece p;if(!lex.TryGetValue(word.Substring(i,len),out p))continue;
                    if(first==len)single=true;
                    int j=i+len;
                    if(score[i]+p.Score>score[j]){score[j]=score[i]+p.Score;from[j]=i;token[j]=p.Id;}
                }
                if(!single&&score[i]-30.365>score[i+first]){
                    score[i+first]=score[i]-30.365;from[i+first]=i;token[i+first]=3;
                }
            }
            int pos=ids.Count;
            for(int j=n;j>0;j=from[j])if(token[j]!=3||ids.Count==pos||ids[ids.Count-1]!=3)ids.Add(token[j]);
            ids.Reverse(pos,ids.Count-pos);
        }
        List<int> Unigram(string text){
            var ids=new List<int>();
            foreach(var word in text.Normalize(NormalizationForm.FormKC).Split((char[])null,StringSplitOptions.RemoveEmptyEntries)){
                Best("▁"+word,ids);
                if(ids.Count>=252)break;
            }
            return ids;
        }
        internal int[] Pair(string a,string b){
            if(lex==null)throw new InvalidOperationException();
            var left=Unigram(a);var right=Unigram(b);
            int x=left.Count,y=right.Count;
            while(x+y>252){if(x>=y)x--;else y--;}
            return new[]{0}.Concat(left.Take(x)).Concat(new[]{2,2}).Concat(right.Take(y)).Concat(new[]{2}).ToArray();
        }
    }
}
