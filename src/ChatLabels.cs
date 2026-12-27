using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace QingChuang
{
    // All presentation-only. Never rename a Codex thread or use a label to route a click.
    static class ChatLabels
    {
        static readonly Regex lead = new Regex(@"^(?:[\s☆★✓✔•·#*_]+|[（(【\[]\s*\d+\s*[\]）)】]\s*|(?:第?[零〇一二三四五六七八九十百]+|\d+)[\s、.．。·:：_－\-—)）]+|\d+(?=[\u3400-\u9fff]))+", RegexOptions.Compiled);
        static readonly Regex end = new Regex(@"(?:\s*(?:[（(【\[]\s*\d+\s*[\]）)】]|[✓✔☆★]+|[\s_]+[0-9]+))+$", RegexOptions.Compiled);
        static readonly Regex nonHan = new Regex(@"[^\u3400-\u9fff]+", RegexOptions.Compiled);
        static readonly Regex digits = new Regex(@"^\d+$", RegexOptions.Compiled);
        // Use the ordinary spoken name first. Match long titles only, so a clear
        // four- or five-character name is never shortened to two characters.
        static readonly Regex note = new Regex(@"[（(【\[][^）)】\]]*[）)】\]]", RegexOptions.Compiled);
        static readonly Regex intro = new Regex(@"^(?:请帮我|帮我|请问|怎样|怎么|如何|学习如何|什么是|有关|关于|了解|请教|做一个|介绍一下)+", RegexOptions.Compiled);
        static readonly Regex separator = new Regex(@"[，,。；;：:！!？?、／/｜|·—\s]+", RegexOptions.Compiled);
        static readonly string[, ] phrases =
        {
            {
                "文档整理",
                "文档整理"
            },
            {
                "汇总数据",
                "数据汇总"
            },
            {
                "检查代码",
                "检查代码"
            },
            {
                "更新网站",
                "更新网站"
            }
        };
        static readonly string[, ] english =
        {
            {
                "photoshop",
                "图片处理"
            },
            {
                "ppt",
                "演示文稿"
            },
            {
                "blender",
                "三维建模"
            }
        };
        public static string Clean(string title)
        {
            string s = (title ?? "").Trim();
            if (s.Length == 0)
                return "";
            s = lead.Replace(s, "").Trim();
            s = end.Replace(s, "").Trim();
            return digits.IsMatch(s) ? "" : s;
        }

        static string Han(string s)
        {
            return nonHan.Replace(s ?? "", "");
        }

        const int Limit = 5;
        static string Brief(string text)
        {
            string h = Han(text);
            if (h.Length <= Limit)
                return h;
            for (int i = 0; i < phrases.GetLength(0); i++)
                if (h.StartsWith(phrases[i, 0], StringComparison.Ordinal))
                    return phrases[i, 1];
            h = intro.Replace(h, "");
            if (h.Length <= Limit)
                return h;
            string[] endings =
            {
                "编辑器",
                "计时器",
                "记忆法",
                "总监",
                "导演",
                "资料库",
                "生成器",
                "管理器",
                "助手",
                "工作室",
                "优化",
                "设置",
                "动画",
                "制作",
                "设计",
                "绘本",
                "教学",
                "剪辑",
                "测试",
                "工具",
                "脚本",
                "培训",
                "方案",
                "分析",
                "流程",
                "指南",
                "视频",
                "实操",
                "管理",
                "平台",
                "工作",
                "规划",
                "教程",
                "说明",
                "操作",
                "问题",
                "方法",
                "调研",
                "整理",
                "图像",
                "资料",
                "创作",
                "学习",
                "业务",
                "参考",
                "开发",
                "维护",
                "系统",
                "课件",
                "项目",
                "接入"
            };
            foreach (int n in new[]
            {
                5,
                4
            }

            )
            {
                string head = h.Substring(0, n);
                if (endings.Any(word => head.EndsWith(word, StringComparison.Ordinal)))
                    return head;
            }

            int split = h.IndexOfAny(new[] { '的', '和', '与', '及', '或', '在', '对' }, 2, Math.Min(4, h.Length - 2));
            if (split >= 3 && split <= Limit)
                return h.Substring(0, split);
            return h.Substring(0, 4);
        }

        static string Pick(string title, string folder)
        {
            string head = note.Replace(title, "").Trim();
            string h = Han(head);
            if (h.Length >= 2 && h.Length <= Limit)
                return h;
            string brand = head.TrimStart('☆', '★', '@', '《', '「', '【');
            for (int i = 0; i < english.GetLength(0); i++)
                if (brand.StartsWith(english[i, 0], StringComparison.OrdinalIgnoreCase))
                    return english[i, 1];
            foreach (string phrase in separator.Split(head))
            {
                string label = Brief(phrase);
                if (label.Length >= 2)
                    return label;
            }

            if (h.Length > 0)
            {
                string shortHead = Brief(h);
                if (shortHead.Length > 0)
                    return shortHead;
            }

            h = Brief(title);
            if (h.Length > 0)
                return h;
            var word = Regex.Match(head, "[A-Za-z0-9]{2,5}");
            if (word.Success)
                return word.Value;
            h = Brief(folder);
            return h.Length == 0 ? "对话" : h;
        }

        static IEnumerable<string> Alternatives(string title, string folder)
        {
            // Distinguish shared stems with meaningful subtitles or a different project.
            foreach (Match m in note.Matches(title))
            {
                string topic = Brief(m.Value);
                if (topic.Length >= 2)
                    yield return topic;
            }

            foreach (string part in separator.Split(title).Skip(1))
            {
                string sub = Brief(part);
                if (sub.Length >= 2)
                    yield return sub;
            }

            string stem = Han(note.Replace(title, ""));
            if (stem.Length >= 6)
            {
                string tail = stem.Substring(stem.Length - 4);
                if ("和与的及在或".IndexOf(tail[0]) < 0)
                    yield return tail;
            }

            string project = Brief(folder);
            if (project.Length >= 2)
                yield return project;
        }

        public static string[] For(IList<WorkItem> list)
        {
            var titles = list.Select(x => Clean(x.Title)).ToArray();
            var labels = titles.Select((v, i) => Pick(v, list[i].Folder)).ToArray();
            // Priority can change at any time. Resolve ties by thread identity, not display order.
            var reserved = new HashSet<string>(labels);
            var used = new HashSet<string>();
            foreach (int i in Enumerable.Range(0, list.Count).OrderBy(i => titles[i] == labels[i] ? 0 : 1).ThenBy(i => list[i].Id, StringComparer.Ordinal))
            {
                if (used.Add(labels[i]))
                    continue;
                string folder = list[i].Folder;
                bool sameFolder = list.Any(other => other != list[i] && other.Folder == folder && Clean(other.Title) == titles[i]);
                foreach (string alt in Alternatives(titles[i], sameFolder ? "" : folder))
                {
                    if (alt.Length <= Limit && !reserved.Contains(alt) && used.Add(alt))
                    {
                        labels[i] = alt;
                        break;
                    }
                }
            }

            return labels;
        }
    }
}
