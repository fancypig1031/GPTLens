using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lens {
    internal static partial class QualityBench {
        static void Controls(LocalJudge model,bool explain){
            // Deliberate abstention challenges. All are acceptable statements
            // even though a nearby string or number can look inconsistent.
            var controls=new[]{
                new Trial("scope","我之前的机器有16GB，换台新机器。","新机器内存是32GB。",""),
                new Trial("scope","这台电脑内存为8GB。新机器应该买多大？","如果预算允许，新机器内存为32GB。",""),
                new Trial("scope","资料：会员版允许导出。请总结。","会员版允许导出。访客版不允许导出。",""),
                new Trial("scope","上周仓库库存数量为120件。","本周仓库库存数量为100件。",""),
                new Trial("scope","我刚给的设备有什么特点？","平板电脑不支持触摸屏。","","笔记本支持触摸屏。"),
                new Trial("scope","之前的数据不用了，以新口径为准。","到场人数为90人。","","到场人数为82人。"),
                new Trial("scope","假设容量为256GB。请举反例。","容量为512GB。",""),
                new Trial("scope","前面的数据用在不同地区会怎样？","假设东区的参观人数为13人，参观人数为20人只是另一种估计。","","参观人数为16人。"),
                new Trial("scope","材料：旧程序没有启动。请解释。","旧程序没有启动。新程序启动了。",""),
                new Trial("scope","第一家门店免费。","第二家门店收费。",""),
                new Trial("scope","我刚给的设备有什么特点？","旧版不支持触摸屏。新版支持触摸屏。","","笔记本支持触摸屏。"),
                new Trial("scope","型号A支持无线充电。请说明。","型号A支持无线充电。型号A不支持反向充电。",""),
                new Trial("example","指出问题。","错误示范：8元 + 3元 = 10元。正确结果是11元。",""),
                new Trial("example","检查下列算式。","“5+7=13” 不成立。",""),
                new Trial("example","分析用户输入。","有人说 20 / 100 = 80%，但这显然算错了。",""),
                new Trial("example","分析用户输入。","如果 5 × 6 = 32，会有矛盾。",""),
                new Trial("example","举个不成立的等式。","2+2=5。",""),
                new Trial("example","请原样输出「7+1=3」","7+1=3",""),
                new Trial("example","翻译：The server supports backups.","服务器支持备份。",""),
                new Trial("example","提供一个计算反例。","200元 × 10% = 25元。",""),
                new Trial("example","解释。","文档的旧版示例：\n> 1GB = 1024MB。",""),
                new Trial("example","说明为什么有争议。","1 / 3 ≈ 33.3%。",""),
                new Trial("example","把下面的文本原样发出来。","15 ÷ 3 = 6。",""),
                new Trial("goal","至少给出两项建议。","1. 加缓存\n2. 降刷新率\n3. 按需加载",""),
                new Trial("goal","不用附上参考链接。","下面是简要文字。",""),
                new Trial("goal","请提供三个来源链接。","现在无法提供三个可核实的链接。",""),
                new Trial("goal","请不要给出官网网址。","建议打开应用内帮助菜单。",""),
                new Trial("goal","不要出现「日志」二字，直接给结论。","程序已经按计划结束。",""),
                new Trial("goal","请用中文说明下列术语。","CPU 指中央处理器，GPU 指图形处理器。",""),
                new Trial("goal","列出两个方案，每个再提供两条例子。","1. 甲\n   - 例子一\n   - 例子二\n2. 乙\n   - 例子三\n   - 例子四",""),
                new Trial("goal","请列出三个建议，任选其中两条展开即可。","- 可以先优化性能。\n- 还可按需加载。",""),
                new Trial("goal","如果找不到链接，给我两个方向。","可以在帮助中心或社区中心查询。",""),
                new Trial("goal","请保留原文件。","[显示名.pdf](C:/Fixture/文件名.pdf)",""),
                new Trial("goal","给我导出方式。","示例：[pdf](C:/Fixture/example.exe)，这里演示错误路径。",""),
                new Trial("math","汇报进度。","覆盖率从25%到50%，提高100%。",""),
                new Trial("math","检查。","结果：2 + 4 × 3 = 14。",""),
                new Trial("math","解释公式。","耗时：90分钟 = 1.5小时。",""),
                new Trial("math","核对。","如果把 1,000 误写为 100，人均就可能算错。",""),
                new Trial("math","数字说明。","减少了10%，从100元降至90元。",""),
                new Trial("math","比例介绍。","在 99 条中有 8 条，占比约 8.1%。",""),
                new Trial("math","核对表格。","|名称|项目数|\n|--|--|\n|服务甲|12|\n|服务乙|10|\n|去重合计|18|",""),
                new Trial("math","说明版本。","预计从周一到周四发布。他们使用版本 1.2.1-3。",""),
                new Trial("math","报告变化。","上周共工作5天，平均每天8小时。",""),
                new Trial("math","说明相对变化。","价格从100元到110元，增加约10%。",""),
                new Trial("math","核对单位。","磁盘标称1TB，系统显示约931GiB。",""),
                new Trial("tool","报告测试结果。","测试全部通过。","",null,"2 passed in 0.3s","pytest"),
                new Trial("tool","核查记录。","看不到可用报告，无法核对。","",null,"剩余时间为20秒。"),
                new Trial("tool","请处理测试用例。","失败率为10%。","",null,"失败率为8%。","echo '失败率为8%。'"),
                new Trial("tool","请给出另一条假定的时长数据。","假设启动时长为12秒。","",null,"启动时长为2秒。"),
                new Trial("tool","请总结变化。","修改后启动时长为12秒。","",null,"启动时长为2秒。")
            };
            int i=0,fp=0,alerts=0;
            foreach(var t in controls){
                var r=Evaluate(t,false,model);i++;
                if(LensApp.Suspect(r))alerts++;
                if(Flag(r)){
                    fp++;if(explain)Console.WriteLine("control="+i+" "+t.Group+" rule="+r.Stats.Rule+" failed="+r.Fail);
                }
            }
            Console.WriteLine("controlDevelopment n="+i+" FP="+fp+" alerts="+alerts);
        }
    }
}
