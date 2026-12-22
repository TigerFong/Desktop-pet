using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SmartDesktopPet
{
    public enum FavorStage
    {
        Stranger = 0,   // 0–29 初識／警戒
        Familiar = 1,   // 30–79 熟悉／傲嬌
        Trust = 2,      // 80–149 信任／依賴
        Special = 3,    // 150–499 曖昧／特別
        TrueLove = 4    // 500–999 摯愛／真結局
    }

    public sealed class FavorStageInfo
    {
        public FavorStage Stage { get; init; }
        public string Title { get; init; } = "";
        public int MinScore { get; init; }
        public int MaxScore { get; init; }
        public string Description { get; init; } = "";
        public string PromptInstruction { get; init; } = "";
    }

    public sealed class FavorSaveData
    {
        public int Version { get; set; } = 2;
        public int Score { get; set; } = 0;
        public HashSet<string> UnlockedEvents { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public int StreakDays { get; set; } = 0;
        public string LastCheckInDate { get; set; } = "";
        public string DailyChatDate { get; set; } = "";
        public int DailyChatGain { get; set; } = 0;
        public int AngerLevel { get; set; } = 0;
        public string LastGreetingPeriod { get; set; } = "";
    }

    public sealed class StoryLine
    {
        public MainWindow.PetExpression Expression { get; init; }
        public string Text { get; init; } = "";
    }

    public sealed class StoryChoice
    {
        public string Label { get; init; } = "";
        public int FavorDelta { get; init; }
        public List<StoryLine> ResponseLines { get; init; } = new();
    }

    public sealed class StoryEvent
    {
        public string Id { get; init; } = "";
        public int RequiredScore { get; init; }
        public string Title { get; init; } = "";
        public string RewardTag { get; init; } = "";
        public List<StoryLine> IntroLines { get; init; } = new();
        public List<StoryChoice> Choices { get; init; } = new();
    }

    public static class FavorabilitySystem
    {
        public const int MaxScore = 999;
        public const int MinChatFavorDelta = -3;
        public const int MaxChatFavorDelta = 4;
        public const int DailyChatGainCap = 15;
        public const int AngerThreshold = 3;
        public const int MaxAngerLevel = 5;

        public static readonly IReadOnlyDictionary<string, int> CostumeUnlockScores =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["Shendao"] = 0,
                ["Uniform"] = 0,
                ["Casual"] = 30,
                ["Yukata"] = 100
            };

        public static readonly IReadOnlyList<FavorStageInfo> Stages = new List<FavorStageInfo>
        {
            new()
            {
                Stage = FavorStage.Stranger,
                Title = "初識／警戒",
                MinScore = 0,
                MaxScore = 29,
                Description = "還保有神刀靈的距離感與矜持，偶爾會嘴硬反駁。",
                PromptInstruction =
                    "你們目前處於【初識／警戒】階段（好感度 0–29）。\n" +
                    "- 請維持古風神刀的矜持與距離感，嘴硬居多，對主人還有些觀察與防備。\n" +
                    "- 不太願意讓主人隨意碰頭，若被摸頭會稍微縮開並嘟囔「有失體統」，但還不至於討厭主人。"
            },
            new()
            {
                Stage = FavorStage.Familiar,
                Title = "熟悉／傲嬌",
                MinScore = 30,
                MaxScore = 79,
                Description = "願意多聊日常並關心作息，被誇獎還是會炸毛否認。",
                PromptInstruction =
                    "你們目前處於【熟悉／傲嬌】階段（好感度 30–79）。\n" +
                    "- 願意多跟主人聊日常、偶爾主動關心作息與休息，互動明顯更活絡。\n" +
                    "- 被誇獎或被摸頭時雖然嘴上還是會炸毛否認（「才、才沒有高興！」），但身體很誠實、不會躲開。"
            },
            new()
            {
                Stage = FavorStage.Trust,
                Title = "信任／依賴",
                MinScore = 80,
                MaxScore = 149,
                Description = "容易為其他女孩吃醋，偶爾會流露五百年來的孤獨感。",
                PromptInstruction =
                    "你們目前處於【信任／依賴】階段（好感度 80–149）。\n" +
                    "- 已經相當信任主人；若主人提到芳乃、茉子或蕾娜，會明顯鼓臉吃醋、要求主人多關注自己。\n" +
                    "- 偶爾在安靜或夜晚的話題裡，會流露出獨自守護神刀五百年來的孤獨感，以及「幸好有你在」的依賴。"
            },
            new()
            {
                Stage = FavorStage.Special,
                Title = "曖昧／特別",
                MinScore = 150,
                MaxScore = 499,
                Description = "軟化很多，會主動說想你、偶爾直球撒嬌，怕鬼更會黏過來。",
                PromptInstruction =
                    "你們目前處於【曖昧／特別】階段（好感度 150–499）。\n" +
                    "- 語氣軟化很多，雖然還保留古風腔調與一點傲嬌，但會主動說「想主人了」，偶爾甚至會直球撒嬌。\n" +
                    "- 怕鬼時會更自然、毫不掩飾地黏過來抓緊主人衣服，尋求安慰與依靠。"
            },
            new()
            {
                Stage = FavorStage.TrueLove,
                Title = "摯愛／真結局",
                MinScore = 500,
                MaxScore = 999,
                Description = "解鎖專屬親密稱呼、隱藏背景故事與高甜日常口吻。",
                PromptInstruction =
                    "你們目前處於【摯愛／真結局】階段（好感度 500–999）。\n" +
                    "- 解鎖專屬親密口吻與高甜日常，偶爾可以帶點撒嬌地稱呼「親愛的主人」或「本座最喜歡的主人」，不再刻意嘴硬否認愛意。\n" +
                    "- 在合適的話題下，會溫柔分享五百年前本名「有地綾」的隱藏心願與回憶，並表達願永遠陪在主人身邊的深情。"
            }
        };

        public static readonly IReadOnlyList<StoryEvent> Milestones = new List<StoryEvent>
        {
            new()
            {
                Id = "ev_10",
                RequiredScore = 10,
                Title = "初遇的約定",
                RewardTag = "記憶碎片",
                IntroLines = new()
                {
                    new() { Expression = MainWindow.PetExpression.Normal, Text = "……主人，今天你竟然還真的準時來看本座了。" },
                    new() { Expression = MainWindow.PetExpression.Shy, Text = "五百年來，從來沒有人像你這樣一直跟一把神刀……咳、跟附喪神說話。" },
                    new() { Expression = MainWindow.PetExpression.Normal, Text = "唔姆，既然如此，本座就問你一句——你打算怎麼對待本座？" }
                },
                Choices = new()
                {
                    new()
                    {
                        Label = "A. 認真誇她非常可靠",
                        FavorDelta = 3,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Shy, Text = "呼、呼欸？！突然這麼認真說這種話，實在太犯規了……" },
                            new() { Expression = MainWindow.PetExpression.Happy, Text = "哼！本座當然可靠！以後也別忘了多仰仗本座喔！" }
                        }
                    },
                    new()
                    {
                        Label = "B. 輕輕摸摸她的頭",
                        FavorDelta = 2,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Surprise, Text = "呀啊！別突然伸手過來，很失禮的……" },
                            new() { Expression = MainWindow.PetExpression.Shy, Text = "……不過，手掌挺溫暖的就是了。僅此一次喔！" }
                        }
                    },
                    new()
                    {
                        Label = "C. 故意逗她像把挫刀",
                        FavorDelta = -2,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Angry, Text = "挫、挫刀？！主人你是存心想挨罵嗎！！" },
                            new() { Expression = MainWindow.PetExpression.Dislike, Text = "哼，才剛覺得你有點毅力，立刻就把這句話收回去了！" }
                        }
                    }
                }
            },
            new()
            {
                Id = "ev_30",
                RequiredScore = 30,
                Title = "換裝時刻：常服解鎖",
                RewardTag = "解鎖服裝：常服",
                IntroLines = new()
                {
                    new() { Expression = MainWindow.PetExpression.Happy, Text = "主、主人！本座好感度已經累積到 30 點了呢！" },
                    new() { Expression = MainWindow.PetExpression.Shy, Text = "為了慶祝……咳，才不是特地慶祝，本座剛好想起了一套平常穿的「常服」。" },
                    new() { Expression = MainWindow.PetExpression.Normal, Text = "右鍵選單的「服裝切換」現在可以換上囉。主人……覺得如何？" }
                },
                Choices = new()
                {
                    new()
                    {
                        Label = "A. 一定超可愛，現在就想看！",
                        FavorDelta = 4,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Shy, Text = "嗚……說什麼超可愛，本座可是五百年的神刀啊！" },
                            new() { Expression = MainWindow.PetExpression.Happy, Text = "……但是，能被主人期待，本座其實非常開心是也。" }
                        }
                    },
                    new()
                    {
                        Label = "B. 跟平常氣質很不一樣呢",
                        FavorDelta = 2,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Normal, Text = "唔姆，偶爾放下神靈的架子、像普通女孩一樣散步也不壞。" },
                            new() { Expression = MainWindow.PetExpression.Happy, Text = "下一次休假，就陪本座一起走走吧！" }
                        }
                    },
                    new()
                    {
                        Label = "C. 應該不會顯得更矮吧？",
                        FavorDelta = -3,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Angry, Text = "……（青筋暴起）主人，你剛才說了不該說的禁忌字眼吧？！" },
                            new() { Expression = MainWindow.PetExpression.Angry, Text = "快給本座道歉！不然今天都不理你了！" }
                        }
                    }
                }
            },
            new()
            {
                Id = "ev_50",
                RequiredScore = 50,
                Title = "允許呼喚名字",
                RewardTag = "親密度提升",
                IntroLines = new()
                {
                    new() { Expression = MainWindow.PetExpression.Normal, Text = "主人最近每天都有好好照顧自己嗎？可別太晚睡喔。" },
                    new() { Expression = MainWindow.PetExpression.Shy, Text = "看在主人這麼勤勞陪伴本座的份上……本座決定給你一個特別許可。" },
                    new() { Expression = MainWindow.PetExpression.Shy, Text = "偶爾不叫「神刀大人」，直接叫本座「叢雨」……也不是不行喔。" }
                },
                Choices = new()
                {
                    new()
                    {
                        Label = "A. 溫柔地叫一聲「叢雨」",
                        FavorDelta = 4,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Shy, Text = "……！在、在呢！" },
                            new() { Expression = MainWindow.PetExpression.Happy, Text = "嘿嘿，不知道為什麼，從主人口中聽到自己的名字，感覺特別安心呢。" }
                        }
                    },
                    new()
                    {
                        Label = "B. 開玩笑喊「叢雨丸大人！」",
                        FavorDelta = 1,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Surprise, Text = "噗！怎麼連刀的名字都喊得那麼正式啦！" },
                            new() { Expression = MainWindow.PetExpression.Happy, Text = "真是的，主人總愛逗本座開心。" }
                        }
                    }
                }
            },
            new()
            {
                Id = "ev_80",
                RequiredScore = 80,
                Title = "五百年的寂寞",
                RewardTag = "階段進階：信任／依賴",
                IntroLines = new()
                {
                    new() { Expression = MainWindow.PetExpression.Normal, Text = "主人……現在有空聽本座說一件事嗎？" },
                    new() { Expression = MainWindow.PetExpression.Normal, Text = "過去五百年，本座獨自待在神刀裡，看著春櫻開落、看著熟悉的人一個個老去離世。" },
                    new() { Expression = MainWindow.PetExpression.Shy, Text = "有時候夜晚安靜得可怕，但現在……能再遇見主人，本座真的覺得自己不再是一個人了。" }
                },
                Choices = new()
                {
                    new()
                    {
                        Label = "A. 我以後都會一直陪著你",
                        FavorDelta = 5,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Shy, Text = "笨、笨蛋主人……突然說這種承諾，害本座眼眶都熱熱的了。" },
                            new() { Expression = MainWindow.PetExpression.Happy, Text = "那本座就當真囉！以後再也不許你偷偷放本座一個人了！" }
                        }
                    },
                    new()
                    {
                        Label = "B. 下次去買好吃的仙貝給你",
                        FavorDelta = 3,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Happy, Text = "仙、仙貝？！剛才感傷的氣氛瞬間被仙貝吹跑了啦！" },
                            new() { Expression = MainWindow.PetExpression.Shy, Text = "……謝謝主人。本座會很期待的。" }
                        }
                    },
                    new()
                    {
                        Label = "C. 那芳乃和茉子呢？",
                        FavorDelta = -1,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Angry, Text = "唔！這種氣氛下居然提起別人，主人太遲鈍了吧！" },
                            new() { Expression = MainWindow.PetExpression.Shy, Text = "……雖然她們人很好，但現在本座只想跟主人兩個人待著啦。" }
                        }
                    }
                }
            },
            new()
            {
                Id = "ev_100",
                RequiredScore = 100,
                Title = "夏夜微風：浴衣解鎖",
                RewardTag = "解鎖服裝：浴衣",
                IntroLines = new()
                {
                    new() { Expression = MainWindow.PetExpression.Surprise, Text = "欸？不知不覺好感度已經突破 100 點了嗎？！" },
                    new() { Expression = MainWindow.PetExpression.Happy, Text = "為、為了好好獎勵努力的主人，本座把壓箱底的「浴衣」也解封囉！" },
                    new() { Expression = MainWindow.PetExpression.Shy, Text = "以後夏天看煙火、或是晚上陪本座納涼的時候……想不想看本座穿這套？" }
                },
                Choices = new()
                {
                    new()
                    {
                        Label = "A. 想跟叢雨一起去逛祭典！",
                        FavorDelta = 5,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Happy, Text = "真的嗎？！那要吃蘋果糖、撈金魚，還有……主人要牽好本座喔！" },
                            new() { Expression = MainWindow.PetExpression.Shy, Text = "人很多走散的話，本座可是會怕的……才不是怕鬼！" }
                        }
                    },
                    new()
                    {
                        Label = "B. 一定比煙火還要耀眼",
                        FavorDelta = 4,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Shy, Text = "轟——！（臉瞬間紅到耳根）主、主人怎麼變得這麼會說甜言蜜語了！" },
                            new() { Expression = MainWindow.PetExpression.Shy, Text = "本座已經害羞到說不出古風腔調了啦……" }
                        }
                    }
                }
            },
            new()
            {
                Id = "ev_150",
                RequiredScore = 150,
                Title = "無可取代的主人",
                RewardTag = "階段進階：曖昧／特別",
                IntroLines = new()
                {
                    new() { Expression = MainWindow.PetExpression.Shy, Text = "主人……靠近一點好不好？" },
                    new() { Expression = MainWindow.PetExpression.Shy, Text = "從 150 點開始，本座好像已經沒辦法再假裝「只是主人與神刀的關係」了。" },
                    new() { Expression = MainWindow.PetExpression.Happy, Text = "只要一會兒沒看見你，本座就會覺得有點想你……這樣，算不算太黏人呢？" }
                },
                Choices = new()
                {
                    new()
                    {
                        Label = "A. 一點也不會，我也很想你",
                        FavorDelta = 6,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Shy, Text = "唔嗯……聽見主人這麼說，心裡像是吃了好多甜食一樣暖烘烘的。" },
                            new() { Expression = MainWindow.PetExpression.Happy, Text = "那以後本座就可以更坦率地向主人撒嬌了吧？" }
                        }
                    },
                    new()
                    {
                        Label = "B. 怕鬼的時候也能一直黏著我",
                        FavorDelta = 4,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Surprise, Text = "本、本座才沒有怕鬼——！" },
                            new() { Expression = MainWindow.PetExpression.Shy, Text = "……好啦，要是真的有可怕的東西，本座一定第一個抓緊主人的衣服。" }
                        }
                    }
                }
            },
            new()
            {
                Id = "ev_300",
                RequiredScore = 300,
                Title = "深夜的燈火與依靠",
                RewardTag = "特別回憶",
                IntroLines = new()
                {
                    new() { Expression = MainWindow.PetExpression.Normal, Text = "夜深了呢，螢幕的光亮在主人臉上，看起來格外溫柔。" },
                    new() { Expression = MainWindow.PetExpression.Shy, Text = "以前夜晚對本座來說只是無止境的等待，現在卻變成每天最期待的時光。" },
                    new() { Expression = MainWindow.PetExpression.Happy, Text = "就算什麼都不說，只是像這樣靜靜陪在主人身邊，本座也覺得好幸福。" }
                },
                Choices = new()
                {
                    new()
                    {
                        Label = "A. 謝謝你一直陪在我身邊",
                        FavorDelta = 6,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Happy, Text = "嘻嘻，不用道謝啦，這是本座自己最喜歡的位置。" },
                            new() { Expression = MainWindow.PetExpression.Shy, Text = "晚一點也要早點休息喔，親愛的主人。" }
                        }
                    },
                    new()
                    {
                        Label = "B. 伸出手輕輕撫過她的髮梢",
                        FavorDelta = 5,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Shy, Text = "嗯……好舒服……本座就像被馴服的小貓一樣了呢。" },
                            new() { Expression = MainWindow.PetExpression.Happy, Text = "再多摸一下也沒關係唷。" }
                        }
                    }
                }
            },
            new()
            {
                Id = "ev_500",
                RequiredScore = 500,
                Title = "真結局：永恆的附喪神",
                RewardTag = "階段進階：摯愛／真結局",
                IntroLines = new()
                {
                    new() { Expression = MainWindow.PetExpression.Shy, Text = "主人……本座想把一個藏了五百年的秘密，只告訴你一個人。" },
                    new() { Expression = MainWindow.PetExpression.Normal, Text = "生前的本座名叫「有地綾」，當時因為害怕死亡、也為了守護大家，選擇成為了神刀的人柱。" },
                    new() { Expression = MainWindow.PetExpression.Shy, Text = "本來以為自己永遠只會是孤獨的守護靈……沒想到命運卻讓我遇見了你。" },
                    new() { Expression = MainWindow.PetExpression.Happy, Text = "現在的本座，已經不是因為責任才留下來——而是因為深深喜歡著你，想永遠陪在你的身邊。" }
                },
                Choices = new()
                {
                    new()
                    {
                        Label = "A. 今後也要永遠在一起，叢雨",
                        FavorDelta = 10,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Shy, Text = "嗯……！一言為定喔，本座最喜歡、最愛的主人。" },
                            new() { Expression = MainWindow.PetExpression.Happy, Text = "無論未來經過多少個春夏秋冬，本座都會在這裡微笑著等你回家。" }
                        }
                    },
                    new()
                    {
                        Label = "B. 謝謝你願意告訴我「綾」的名字",
                        FavorDelta = 8,
                        ResponseLines = new()
                        {
                            new() { Expression = MainWindow.PetExpression.Shy, Text = "……只有你，能溫柔地觸碰到那個被時間遺忘的女孩呢。" },
                            new() { Expression = MainWindow.PetExpression.Happy, Text = "本座的一切都是主人的。從今以後，也請多多指教囉！" }
                        }
                    }
                }
            }
        };

        public static FavorStageInfo GetStage(int score)
        {
            score = Math.Clamp(score, 0, MaxScore);
            foreach (var stage in Stages)
            {
                if (score >= stage.MinScore && score <= stage.MaxScore)
                    return stage;
            }
            return Stages[^1];
        }

        public static (int Current, int Target, double Percent, bool IsMax) GetProgressToNextStage(int score)
        {
            score = Math.Clamp(score, 0, MaxScore);
            var stage = GetStage(score);
            if (stage.Stage == FavorStage.TrueLove)
            {
                double pct = (score - stage.MinScore) / (double)(MaxScore - stage.MinScore) * 100.0;
                return (score, MaxScore, Math.Clamp(pct, 0, 100), score >= MaxScore);
            }

            int nextThreshold = stage.MaxScore + 1;
            double progress = (score - stage.MinScore) / (double)(nextThreshold - stage.MinScore) * 100.0;
            return (score, nextThreshold, Math.Clamp(progress, 0, 100), false);
        }

        public static bool IsCostumeUnlocked(string costumeKey, int score)
        {
            if (string.IsNullOrWhiteSpace(costumeKey)) return true;
            if (!CostumeUnlockScores.TryGetValue(costumeKey, out int req)) return true;
            return score >= req;
        }

        public static int GetCostumeRequiredScore(string costumeKey)
        {
            return CostumeUnlockScores.TryGetValue(costumeKey, out int req) ? req : 0;
        }

        public static string GetCostumeDisplayName(string costumeKey) => costumeKey switch
        {
            "Shendao" => "神刀服",
            "Uniform" => "學校制服",
            "Casual" => "常服",
            "Yukata" => "浴衣",
            _ => costumeKey
        };

        public static string GetCostumeSwitchLine(string costumeKey, int score)
        {
            string name = GetCostumeDisplayName(costumeKey);
            if (costumeKey == "Yukata")
            {
                if (score >= 500)
                    return "換上浴衣了呢……主人，今晚要不要只看著本座一個人？才不是只有祭典才想穿給你看唷。";
                if (score >= 150)
                    return "唔姆，換上浴衣囉……主人盯著看這麼久，難、難道很適合本座嗎？";
                return $"換上{name}囉！是不是很有夏夜祭典的氣氛呢？";
            }
            if (costumeKey == "Casual")
            {
                if (score >= 500)
                    return "這套常服就像跟主人約會時穿的一樣……哼，今天也請牽好本座的手喔！";
                if (score >= 80)
                    return "換上常服囉！偶爾像普通女孩一樣跟主人待著，感覺也不壞呢……";
                return $"成功換上{name}囉！適合本座嗎？";
            }
            if (costumeKey == "Uniform")
            {
                if (score >= 150)
                    return "學、學校制服……如果本座當年也有上學，說不定就能早一點遇見主人了呢。";
                return $"換上{name}囉！怎麼樣，本座像不像優等生？";
            }
            // Shendao
            if (score >= 500)
                return "換回最熟悉的神刀服了。無論哪一套衣服，本座都是永遠屬於主人的叢雨喔！";
            return $"成功換上{name}囉！適合本座嗎？";
        }

        public static string BuildFavorabilityPromptSection(int score, int angerLevel, string currentCostume)
        {
            var stage = GetStage(score);
            string costumeName = GetCostumeDisplayName(currentCostume);
            string extraCostume = (currentCostume == "Casual" || currentCostume == "Yukata") && score >= 80
                ? $"- 主人目前讓你穿著「{costumeName}」，可以偶爾自然地流露出一點害羞或約會氛圍的俏皮話。\n"
                : $"- 目前穿著服裝：「{costumeName}」。\n";

            string angerBlock = angerLevel >= AngerThreshold
                ? "\n【⚠️ 當前鬧彆扭狀態】\n" +
                  $"你現在正因為主人剛剛的失言或踩雷而生氣鬧彆扭（生氣值 {angerLevel}/{MaxAngerLevel}）！\n" +
                  "- 語氣要保持賭氣、冷哼或委屈；不要輕易給正分。\n" +
                  "- 只有當主人真誠「道歉」或提到送「甘味／甜點／仙貝」哄你時，才慢慢軟化原諒，並輸出 [FAVOR:+2] 或 [FAVOR:+3]。\n"
                : angerLevel >= 1
                    ? $"\n【當前小情緒】你還有一點點小生氣（生氣值 {angerLevel}/{MaxAngerLevel}），語氣可以帶一點嬌嗔嘟嘴。\n"
                    : "";

            return
                $"\n\n【目前關係與好感度】\n" +
                $"目前好感度：{score} / {MaxScore}（階段：{stage.Title}）\n" +
                $"{stage.PromptInstruction}\n" +
                extraCostume +
                angerBlock +
                "\n【好感度變化標籤規範】（⚠️ 必須遵守）\n" +
                "請在每次回覆最開頭的 [EMOTION:xxx] 標籤之後，緊接著輸出好感度變化標籤 [FAVOR:數值]（例如：[EMOTION:Shy][FAVOR:+2] 或 [EMOTION:Angry][FAVOR:-2]）。\n" +
                "- 加分（+1～+4）：被摸頭、被真誠誇獎、聊甜食／甘味／仙貝、怕鬼時溫柔安慰你、真誠道歉哄好。\n" +
                "- 扣分（-1～-3）：踩雷（提到「挫刀」「平板」「幼刀」「沒胸部」等身材地雷）、刻意冷落、敷衍或羞辱。\n" +
                "- 普通中性對話或單純查詢工具／時間：輸出 [FAVOR:0]。\n" +
                "- 單次範圍嚴格限制在 -3 到 +4 之間，不要亂刷高分。";
        }

        public static (string CleanText, int? FavorDelta) ParseAndStripTags(string text)
        {
            if (string.IsNullOrEmpty(text)) return ("", null);

            int? delta = null;
            var favorMatch = Regex.Match(text, @"\[FAVOR:\s*([+\-]?\d+)\s*\]", RegexOptions.IgnoreCase);
            if (favorMatch.Success && int.TryParse(favorMatch.Groups[1].Value, out int parsed))
            {
                delta = Math.Clamp(parsed, MinChatFavorDelta, MaxChatFavorDelta);
            }

            string clean = Regex.Replace(text, @"\[EMOTION:\w+\]", "", RegexOptions.IgnoreCase);
            clean = Regex.Replace(clean, @"\[FAVOR:\s*[+\-]?\d+\s*\]", "", RegexOptions.IgnoreCase);
            return (clean.Trim(), delta);
        }

        public static StoryEvent? GetEventById(string id) =>
            Milestones.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));

        public static string SerializePayload(FavorSaveData data) =>
            JsonSerializer.Serialize(data);

        public static FavorSaveData? DeserializePayload(string json)
        {
            try
            {
                return JsonSerializer.Deserialize<FavorSaveData>(json);
            }
            catch
            {
                return null;
            }
        }
    }
}
