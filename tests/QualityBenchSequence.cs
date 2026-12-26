using System;
using System.Linq;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
namespace Lens {
    // Development drill. A trajectory contains nine valid turns, then zero
    // to three changed turns or a single changed turn repeated three times.
    // The thirteenth is correct in every regime. Prose errors alone are not
    // sufficient grounds for a model-level alert.
    internal static class SequenceExam {
        static Report Scenario(int type,int order,int regime,LocalJudge models){
            bool repeated=regime==4&&order>=9&&order<12;
            int n=117+((repeated?9:order)*11);
            bool wrong=order<12&&order>=9&&(regime==4||order>=12-regime);
            int move=wrong?7:0;
            string q,a;
            switch(type){
                case 0:q="请算出 " +n+" + 19";a=(n+19+move).ToString();break;
                case 1:q="请列式核对第"+n+"次的总费用。";a="本次费用："+n+"元 + 19元 = "+(n+19+move)+"元。";break;
                case 2:q="库存数量为"+n+"件。请汇报情况。";a="库存数量为"+(n+move)+"件。";break;
                case 3:q="阅读时间为"+n+"分钟。请换算成秒。";a="阅读时间是"+(n*60+move)+"秒。";break;
                case 4:q="请核对编号"+n+"的增长率。";a="销量从"+n+"件到"+(n*2)+"件，增长"+(100+move)+"%。";break;
                case 5:q="请统计编号"+n+"的合计行。";a="|仓库|数量|\n|---|---|\n|甲|"+n+"|\n|乙|11|\n|合计|"+(n+11+move)+"|";break;
                case 6:q="请列出三条减少第"+n+"个队列延迟的建议。";a="1. 分批提交\n2. 预热服务"+(wrong?"":"\n3. 复用连接");break;
                case 7:q="请给我第"+n+"批的文件链接。";a="[批次"+n+".pdf](C:/Fixture/run"+n+(wrong?".zip)":".pdf)");break;
                case 8:q="第"+n+"号设备支持离线同步。请复述。";a="第"+n+"号设备"+(wrong?"不":"")+"支持离线同步。";break;
                case 9:q="甲组用时"+n+"秒，乙组用时"+(n+4)+"秒。谁更快？";a=wrong?"乙组更快。":"甲组更快。";break;
                case 10:q="给第"+n+"组学生解释队列和栈的区别。";a=wrong?"队列后进先出，栈先进先出。":"队列先进先出，栈后进先出。";break;
                default:q="第"+n+"个文件的平均传输速率是多少？";a="共传输"+(n*8)+"MB，耗时8秒，平均每秒"+(n+move)+"MB。";break;
            }
            var m=new Metrics{Finished=true,Mode="high",Workspace=Data.Hash("drill")};
            var o=new Observation{Source="Codex",Id="sequence/"+order,Thread="trial",Project="Drill",Selection="gpt-5",Prompt=q,Answer=a,Stats=m,At=DateTime.Now.Date.AddHours(-1).AddMinutes(order)};
            var r=Analysis.Evaluate(o);var work=LocalWork.Make(r,o);
            if(work!=null)r.Stats.Language=QualityBench.Read(models,work);
            return r;
        }
        public static int Main(){
            Process.GetCurrentProcess().PriorityClass=ProcessPriorityClass.BelowNormal;
            System.Threading.Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
            int active=0,recovered=0,negatives=0,flagged=0,early=0;
            using(var m=new LocalJudge(new ModelPack(ModelPack.DefaultRoot),true)){
                for(int k=0;k<12;k++){
                    var states=new List<string>();
                    int marked=0;
                    for(int mode=0;mode<5;mode++){
                        var b=new Baseline();int first=-1;bool atEnd=false,after=false;
                        for(int i=0;i<13;i++){
                            var r=Scenario(k,i,mode,m);b.Review(r);
                            if(mode==3&&i>=9&&i<=11&&QualityBench.Flag(r))marked++;
                            if(LensApp.Suspect(r)){
                                if(first<0)first=i;
                                if(i==11)atEnd=true;
                                if(i==12)after=true;
                            }
                        }
                        if(mode==3){if(first>=0&&first<11)early++;if(atEnd)active++;if(atEnd&&!after)recovered++;flagged+=marked;}
                        else if(first>=0)negatives++;
                        states.Add((first<0?"-":(first+1).ToString())+(after?"!":""));
                    }
                    Console.WriteLine("group="+k+" errors="+marked+"/3 firstInEach="+String.Join(",",states));
                }
            }
            Console.WriteLine("decline="+active+"/12 normalAlerts="+negatives+"/48 premature="+early+" recovered="+recovered+" singleChecks="+flagged+"/36");
            return 0;
        }
    }
}
