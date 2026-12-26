using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Lens {
    // Validate declarations and names without touching the target. Only
    // an explicit label makes a check. An icon or a bare URL adds nothing.
    internal static class ReplyLinks {
        static readonly Regex File=LocalText.Re(@"(?<!!)\[(?<label>[^\[\]\r\n]{1,140})\]\((?:<(?<file>(?:[a-z]:[/\\]|file:///|/)[^<>\r\n?#]{1,540})>|(?<file>(?:[a-z]:[/\\]|file:///|/)[^<>()\r\n?#]{1,540}))(?:#L?\d+(?:-L?\d+)?|:\d+)?\)");
        static readonly Regex Bare=LocalText.Re(@"^\s*[\x60*]{0,2}(?<name>[\w ()（）\[\] .\-]{1,116}\.(?<ext>pdf|pptx?|xlsx?|docx?|zip|exe|msi|apk|html|md|csv|json|mp[34]|wav|gif|png|webp|jpe?g|py|cs|ts|tsx|jsx?|txt|css|xml|bin|7z|rar|tar|gz|rtf|odt|ods|odp|svg|eps|ico|sql|log|bat|cmd|ps1|msix|mkv|mov|webm|aac|flac|ogg|avi|ipynb))(?:#L?[0-9]{1,7}|:[0-9]{1,7})?[\x60*]{0,2}\s*$");
        static readonly Regex Type=LocalText.Re(@"^(?:(?:下载|打开|查看|获取|最终|完整|新版|最新|原始|源|导出|在线|本地|附件|生成|报告|正文|预览|文档|文件|第[一二三四\d]份|高清|打印|源码|安装|压缩)[ \t·\-]*){0,4}(?<ext>PDF|PPTX?|DOCX?|XLSX?|ZIP|EXE|CSV|PNG|JPG|HTML|Word|Excel|Markdown)(?:[ \t·\-]*(?:版|版本|报告|文件|附件|原文|文档|预览|下载|安装包|表格|压缩包|源文件|格式|包|成品|原件|图片)){0,3}$");
        static readonly Regex Ignore=LocalText.Re(@"(?s)\x60{3}.*?(?:\x60{3}|$)|~{3}.*?(?:~{3}|$)|(?m:^[ \t]*>[^\n]*)");
        static readonly Regex Wants=LocalText.Re(@"(?:请|需要|帮我|给我|打包|保存|提供|生成|转成|导出|发我|输出|交付|做成|上传|发布)(?:[ \t]*[\u4e00-\u9fff]){0,9}[ \t]*(?<ext>PDF|Word|Excel|Markdown|DOCX|PPTX|XLSX|EXE|ZIP|CSV|PNG|HTML)(?![a-z])");
        static readonly Regex Deliver=LocalText.Re(@"已(?:经)?(?:全部|成功|重新)?(?:生成|打包|保存|输出|导出|发布|整理|做成|制作|转换|上传|完成)|下载(?:文件|地址|链接)?[：:]|已放在");
        static readonly Regex Exclude=LocalText.Re(@"示例|举例|例如|假设|无法|尚未|未能|还没有|没有生成|未生成|仅供参考|下一步|建议|可能|请自行|将会");
        static string Ext(string ext){
            switch(ext.ToLowerInvariant()){
                case "word":return "docx";case "markdown":return "md";case "excel":return "xlsx";case "jpeg":return "jpg";
                default:return ext.ToLowerInvariant();
            }
        }
        internal static void Assess(string q,string a,Metrics m,CheckBag b){
            if(!a.Contains("]("))return;
            var text=Ignore.Replace(a,"");
            var kinds=new HashSet<string>();
            foreach(Match match in File.Matches(text).Cast<Match>().Take(48)){
                string location=match.Groups["file"].Value;
                if(location.StartsWith("//")||location.Contains("...")||location.Contains("…"))continue;
                location=TaskProof.Normal(location.StartsWith("file:///",StringComparison.OrdinalIgnoreCase)?location:Uri.UnescapeDataString(location));
                if(location==""||location.Contains("#")||location.Contains("?")||location.Contains("/./"))continue;
                string name=location.Substring(location.LastIndexOf('/')+1);
                var file=Bare.Match(name);
                // Only labels need a known type. A returned ".bin" or an
                // unfamiliar explicit extension is still distinct from PDF.
                var suffix=Regex.Match(name,@"(?i)\.([a-z][a-z0-9]{0,9}|7z)$");
                if(!file.Success&&!suffix.Success)continue;
                string actual=Ext(file.Success?file.Groups["ext"].Value:suffix.Groups[1].Value);
                kinds.Add(actual);
                string label=match.Groups["label"].Value.Trim(' ','*',(char)96);
                var named=Bare.Match(label);
                var typed=Type.Match(label);
                if(!named.Success&&!typed.Success)continue;
                if(Exclude.IsMatch(text.Substring(Math.Max(0,match.Index-28),Math.Min(28,match.Index))))continue;
                string expect=Ext((named.Success?named:typed).Groups["ext"].Value);
                bool ext=expect==actual||!named.Success&&(expect=="ppt"&&actual=="pptx"||label.ToLowerInvariant().Contains("word")&&actual=="doc"||label.ToLowerInvariant().Contains("excel")&&actual=="xls");
                // A friendly filename and the stored filename may differ.
                // Only compare the complete name on a match. Different
                // extensions on an unambiguous label are actionable.
                if(named.Success&&ext&&!name.Equals(named.Groups["name"].Value,StringComparison.OrdinalIgnoreCase))continue;
                b.Mark(AnswerChecks.Link,Data.Hash(location.ToLowerInvariant()),ext);
            }
            if(kinds.Count==0||q.Length==0||q.Length>1400||!Deliver.IsMatch(text)||Exclude.IsMatch(text)||
               Regex.IsMatch(q,@"[?？]|例如|示例|假设|如果|不需要|无需|不要|怎么|是否|能否|如何|不用|别|不可|可以吗|(?:读取|分析|解析|比较|检查|参考|已有|使用|根据|这个|打开)\s*.{0,8}(?:pdf|docx|pptx|exe)",RegexOptions.IgnoreCase))return;
            foreach(Match ask in Wants.Matches(q).Cast<Match>().Take(5)){
                string kind=Ext(ask.Groups["ext"].Value);
                // The type of a returned link can meet a requested format.
                // Never infer a missing delivery from a missing visible link.
                if(kinds.Contains(kind)&&b.Row.Checked[AnswerChecks.Link]==0&&(m.Goals==null||!m.Goals.Any(g=>!g.Command&&g.Result>0)))
                    b.Mark(AnswerChecks.Request,"format/"+kind,true);
            }
        }
    }
}
