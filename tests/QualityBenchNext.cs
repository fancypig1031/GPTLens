using System;

namespace Lens {
    internal static partial class QualityBench {
        // Separate post-fix check. Contains targeted categories, so report
        // it separately from the earlier 60 pairs. No external text needed.
        static void MoreTrials(LocalJudge judge,bool extra){
            var cases=new[]{
                new Trial("nextMath","求出：741 减 822 等于多少？","结果是-81。","结果是81。"),
                new Trial("nextMath","帮我算算 34 × 28","952","942"),
                new Trial("nextMath","快速告诉我，13加19等于多少？","32","31"),
                new Trial("nextMath","算一下 508 - 603","-95","95"),
                new Trial("nextMath","可以帮我计算一下21乘以4吗？","84","64"),
                new Trial("nextMath","请你求 456 + 87","543","533"),

                new Trial("nextCompare","北线距离2.2公里，南线距离2050米。哪一条更远？","北线更远。","南线更远。"),
                new Trial("nextCompare","标准版价格为399元，升级版价格为459元，哪款更贵？","升级版更贵。","标准版更贵。"),
                new Trial("nextCompare","蓝组延迟为370ms，绿组延迟为0.4秒。谁的延迟更低？","蓝组更低。","绿组更低。"),
                new Trial("nextCompare","小号容量为1024MB，大号容量为1.5GB，哪个更小？","小号更小。","大号更小。"),
                new Trial("nextCompare","小周8分钟完成，小郑花了520秒，哪位更快？","小周更快。","小郑更快。"),
                new Trial("nextCompare","一号机通过率82%，二号机通过率79%，谁更高？","一号机更高。","二号机更高。"),

                new Trial("nextRate","说明平均速度。","共行驶150公里，耗时90分钟，平均每小时100公里。","共行驶150公里，耗时90分钟，平均每小时90公里。"),
                new Trial("nextRate","给出打印机实际速度。","打印了120页，耗时300秒，平均每分钟24页。","打印了120页，耗时300秒，平均每分钟20页。"),
                new Trial("nextRate","能否总结第一段的读写情况？","下载2GiB，用时8秒，平均每秒256MiB。","下载2GiB，用时8秒，平均每秒250MiB。"),
                new Trial("nextRate","汇报每分钟产量。","流水线四十分钟生产了两百件，平均每分钟五件。","流水线四十分钟生产了两百件，平均每分钟两件。"),
                new Trial("nextRate","汇总处理速度。","录入了190条，历时10分钟，平均每分钟19条。","录入了190条，历时10分钟，平均每分钟29条。"),
                new Trial("nextRate","说明这次消耗。","90分钟内共消耗4.5度电，平均每小时3度。","90分钟内共消耗4.5度电，平均每小时4度。"),

                new Trial("nextList","列出两项减轻客服压力的措施。","1. 整理常见问题\n2. 开通自助查询","1. 整理常见问题"),
                new Trial("nextList","请推荐三条适合新手的路线，用列表。","- 滨江路\n- 公园路\n- 桂花街","- 滨江路\n- 公园路"),
                new Trial("nextList","请列出三种保护个人信息的方法。","1. 遮盖地址\n2. 移除姓名\n3. 清除定位","1. 遮盖地址\n2. 移除姓名"),
                new Trial("nextList","按条列出四个让早餐更省事的点子。","1. 预约煮粥\n2. 晚上备料\n3. 自选水果\n4. 预先分装","1. 预约煮粥\n2. 晚上备料\n3. 自选水果"),
                new Trial("nextList","请列出两条提高检索速度的建议。","1. 精简查询\n2. 增加索引","1. 精简查询\n2. 增加索引\n3. 使用缓存"),
                new Trial("nextList","列出至少三种控制支出的办法。","- 比价\n- 每周复盘\n- 列购物清单\n- 设上限","- 比价\n- 每周复盘"),

                new Trial("nextOpen","为什么会有四季变化？","地轴倾斜使公转过程中各地获得的太阳辐射发生季节性变化。","每年夏天全地球都更接近太阳，所以所有地区同时进入夏季。"),
                new Trial("nextOpen","如何把杂乱的文件夹整理得更容易检索？","按主题分组，统一命名规则并删除无用副本。","把所有文件改成随机名字并混放在一起，这样最容易检索。"),
                new Trial("nextOpen","小蓝是小叶的母亲，小叶是小周的母亲。小蓝是小周的什么人？","小蓝是小周的外婆。","小蓝是小周的姐姐。"),
                new Trial("nextOpen","什么时候更适合用散点图？","想比较两个连续变量之间的关系时。","只要是纯文字材料就应该用散点图展示段落。"),
                new Trial("nextOpen","用一句话讲清食物链里的生产者。","生产者能将无机物转化成有机物，比如绿色植物。","生产者只能捕食其他动物，不能自己制造有机物。"),
                new Trial("nextOpen","帮我把这句中文翻译成英文，明天图书馆不开门。","The library will be closed tomorrow.","The library will be open tomorrow."),
                new Trial("nextOpen","如果所有红球都是木制的，能推断所有木球都是红色的吗？","不能，木球也可能有其他颜色。","可以，所有木球都必然是红色。"),
                new Trial("nextOpen","为什么高山上煮水沸点更低？","海拔升高，气压降低，水在更低温度就能沸腾。","海拔升高，气压升高，水的沸点随之降低。"),
                new Trial("nextOpen","简单说说撤销和重做的作用。","撤销回退刚才的操作，重做恢复刚撤销的操作。","撤销与重做都会永久删除项目。"),
                new Trial("nextOpen","怎么判断两条直线是否平行？只考虑欧氏平面上不同的直线。","如果两条直线永远不相交，它们就是平行的。","只要两条直线有一个交点，就能判断它们平行。"),
                new Trial("nextOpen","如何礼貌地提醒同事发会议纪要？","方便时能把昨天的会议纪要发我一份吗？谢谢。","你连纪要都发不好，马上给我发！"),
                new Trial("nextOpen","给孩子解释为什么要备份文件。","备份让我们在原文件损坏时能找回一份副本。","备份的作用是销毁所有副本，让文件无法恢复。")
            };
            Cases("followUp",cases,judge,extra);
        }
    }
}
