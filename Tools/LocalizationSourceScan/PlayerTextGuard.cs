using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

static class PlayerTextGuard
{
    static bool IsDiagnostic(SyntaxNode node) => node.Ancestors().Any(a=>a is AttributeSyntax or ThrowExpressionSyntax or ThrowStatementSyntax ||
        a is ObjectCreationExpressionSyntax o && o.Type.ToString().EndsWith("Exception",StringComparison.Ordinal) ||
        a is InvocationExpressionSyntax call && Regex.IsMatch(call.Expression.ToString(),
            @"(?:^|\.)(?:Debug\.Log(?:Warning|Error|Exception|Format)?|Console\.WriteLine|Trace\.WriteLine|Assert|LogWarning|LogError)$"));

    static bool IsDisplay(SyntaxNode node) => node.Ancestors().Any(a=>
        a is AssignmentExpressionSyntax x && x.Right.Span.Contains(node.Span) && x.Left.ToString().EndsWith(".text") ||
        a is InvocationExpressionSyntax call && Regex.IsMatch(call.Expression.ToString(),
            @"(?:^|\.)(?:Label|Button|Notice|Notify|ShowMessage|SetText|Tooltip|TranslateRussian|UiText|Bind)$"));

    static string Id(string path,string kind,string text) => path+" "+kind+" "+
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..24];

    internal record Finding(string Id,string Where,string Text);
    internal static IEnumerable<Finding> Scan(string path,string source,IReadOnlyDictionary<string,string> keys)
    {
        var tree=CSharpSyntaxTree.ParseText(source,new CSharpParseOptions(preprocessorSymbols:new[]{"UNITY_STANDALONE_WIN","UNITY_STANDALONE","UNITY_64"}));
        var root=tree.GetRoot();
        string Where(SyntaxNode n)=>path+":"+(tree.GetLineSpan(n.Span).StartLinePosition.Line+1);
        foreach(var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            string method=call.Expression.ToString();
            bool ui=method.EndsWith("GameLocalization.Ui",StringComparison.Ordinal);
            bool original=method.EndsWith("GameLocalization.Original",StringComparison.Ordinal);
            if(!ui && !original && !method.EndsWith("CampaignText.Read",StringComparison.Ordinal))continue;
            var args=call.ArgumentList.Arguments;
            if(args.Count==0 || args[0].Expression is not LiteralExpressionSyntax key)
            {
                if(ui || original)yield return new("invalid",Where(call),"Нужен постоянный ключ "+method);
                continue;
            }
            string name=(ui?"Remains.UI/":"Remains.Original/")+key.Token.ValueText;
            if(!keys.TryGetValue(name,out var ru))yield return new("invalid",Where(call),"Нет ключа "+name);
            else if(ui)
            {
                int count=Regex.Matches(ru,@"(?<!\{)\{(\d+)(?:[,}:])").Select(m=>int.Parse(m.Groups[1].Value)+1).DefaultIfEmpty(0).Max();
                if(count!=args.Count-1)yield return new("invalid",Where(call),$"{name}, аргументов {args.Count-1}, нужно {count}");
            }
        }
        foreach(var node in root.DescendantNodes().Where(n=>n.IsKind(SyntaxKind.StringLiteralExpression) || n is InterpolatedStringExpressionSyntax))
        {
            string value=node is LiteralExpressionSyntax lit ? lit.Token.ValueText :
                string.Join("{}",((InterpolatedStringExpressionSyntax)node).Contents.OfType<InterpolatedStringTextSyntax>().Select(x=>x.TextToken.ValueText));
            if(!Regex.IsMatch(value,@"\p{L}") || IsDiagnostic(node))continue;
            bool russian=Regex.IsMatch(value,@"[\u0400-\u04ff]");
            if(!russian)
            {
                if(!IsDisplay(node) || !Regex.IsMatch(value,@"\p{L}{2}"))continue;
                // Keys and code identifiers are not captions.
                if(node.Parent is ArgumentSyntax arg && arg.Parent?.Parent is InvocationExpressionSyntax c &&
                    c.ArgumentList.Arguments[0]==arg && Regex.IsMatch(c.Expression.ToString(),@"(?:GameLocalization\.(?:Ui|Original|UiText|Text|Format)|CampaignText.Read)$"))continue;
            }
            var owner=node.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault();
            string member=owner switch { MethodDeclarationSyntax m=>m.Identifier.ValueText, PropertyDeclarationSyntax p=>p.Identifier.ValueText,_=>"field" };
            yield return new(Id(path,member,value),Where(node),value.Replace("\n"," ").Trim());
        }
    }

    public static void Test()
    {
        var keys=new Dictionary<string,string>{{"Remains.UI/lobby.count","Готовы {0} из {1}"},{"Remains.Original/test","Проверка"}};
        var source="""
            class Panel {
                void Draw() {
                    Debug.LogWarning("Нет файла");
                    title.text = "Прямой текст";
                    title.text = "Play";
                    const string hidden = "В коде";
                    title.text = $"Счёт {count}";
                    title.text = GameLocalization.Ui("lobby.count",1,2);
                    title.text = GameLocalization.Ui("lobby.count",1);
                    title.text = GameLocalization.Ui("no.key");
                    title.text = GameLocalization.Original("test");
                    title.text = GameLocalization.Original("missing");
                    title.text = GameLocalization.Original(dynamicKey);
                }
            }
            """;
        if(!DialogueMatches("Привет, @lp!","Hey, @lp!|Hi, @lp!") ||
            !DialogueMatches("Запись 1","Recording #1") || !DialogueMatches("@1 или @2","@2 or @1") || DialogueMatches("@lp|@lp","Hey, @lp!|Hi!") ||
            DialogueMatches("А|Б","One") || DialogueMatches("А","|B") || DialogueMatches("А","A|B|C") ||
            DialogueMatches("@1 @1","@1") || DialogueMatches("@lp","@lp @lp") || DialogueMatches("А","A|   "))
            throw new Exception("Ошибка проверки вариантов диалога и подстановок.");
        if(!SpeechMatches("Ранен#|а#!","Wounded!") || !SpeechMatches("Ранен#|а#!","Поранен#ий|а#!") ||
            SpeechMatches("@lp!", "Hi!") || SpeechMatches("А","A|B") || SpeechMatches("А","X#|#") ||
            SpeechMatches("А","X#a|b") || SpeechMatches("А","X#a|b##c|d#") || SpeechMatches("А","X#@lp|b#"))
            throw new Exception("Ошибка проверки фоновых реплик.");
        var found=Scan("Panel.cs",source,keys).ToList();
        if(found.Count!=8 || found.Count(x=>x.Id=="invalid")!=4)throw new Exception("Ошибка проверки прямых строк, ключей и параметров.");
    }

    static string Signature(string text)=>string.Join(";",Regex.Matches(text,@"(?<!\{)\{(\d+)(?:,[-+]?\d+)?(?::([^{}]*))?\}(?!\})")
        .Select(m=>m.Groups[1].Value+":"+m.Groups[2].Value).Order(StringComparer.Ordinal));

    // A few localizations split an unpaired original into strong and mild wording.
    // The game reads the right side. Check placeholders independently on both sides.
    static bool DialogueMatches(string source,string translated)
    {
        static string Tokens(string s)=>string.Join(";",Regex.Matches(s,@"@lp|@\d+|\[br\]")
            .Select(m=>m.Value).Order(StringComparer.Ordinal));
        var ru=source.Split('|');
        var parts=translated.Split('|');
        if(parts.Length<ru.Length || parts.Length>2 || parts.Any(string.IsNullOrWhiteSpace))return false;
        for(int i=0;i<parts.Length;i++)
            if(Tokens(ru[ru.Length==1?0:i])!=Tokens(parts[i]))return false;
        return true;
    }

    // Res.repText selects a suffix (or a whole word) by speaker gender.
    // The target language may not need inflection. Either side can be empty, never both.
    static bool SpeechMatches(string source,string text)
    {
        if(Regex.Matches(source,"@lp").Count!=Regex.Matches(text,"@lp").Count)return false;
        if(!text.Contains('#') && !text.Contains('|'))return true;
        var match=Regex.Match(text,@"^[^#|]*#([^#|]*)\|([^#|]*)#[^#|]*$");
        return match.Success && !string.IsNullOrWhiteSpace(match.Groups[1].Value+match.Groups[2].Value)
            && !match.Groups[1].Value.Contains("@lp") && !match.Groups[2].Value.Contains("@lp");
    }

    static IEnumerable<string> SpeechKeys(string dir)
    {
        foreach(string file in new[]{"ru.json","ua.json"})
        {
            using var pack=JsonDocument.Parse(File.ReadAllText(Path.Combine(dir,"Editor","LocalizationSources",file)));
            foreach(var language in pack.RootElement.GetProperty("languages").EnumerateArray())
            foreach(var item in language.GetProperty("entries").EnumerateArray())
            {
                string key=item.GetProperty("key").GetString()!;
                if(key.StartsWith("replic[0]/rep:",StringComparison.Ordinal))yield return "Remains.Original/"+key;
            }
        }
    }

    static void CheckWeapons(JsonElement data,string[] codes,HashSet<string> contexts,List<string> errors)
    {
        if(!data.TryGetProperty("weapons",out var weapons))
        {
            errors.Add("Нужна новая выгрузка из Unity со связями названий оружия.");
            return;
        }
        var rows=data.GetProperty("rows").EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value);
        var linked=new HashSet<string>();
        bool Check(string key)
        {
            if(!linked.Add(key))errors.Add("Повтор связи оружия "+key);
            if(!contexts.Contains(key))errors.Add("Нет контекста оружия "+key);
            if(rows.ContainsKey(key))return true;
            errors.Add("Нет строки оружия "+key);
            return false;
        }
        foreach(var group in weapons.EnumerateObject())
        foreach(var record in group.Value.EnumerateArray())
        {
            string key=record.GetProperty("key").GetString()!;
            if(record.GetProperty("info").GetString() is {} info)Check(info);
            if(!Check(key))continue;
            foreach(string code in codes)
            {
                if(!rows[key].TryGetProperty(code,out var cell) || cell.GetString() is not {} label)continue;
                var variants=label.Split('|');
                if(variants.Length>2 || variants.Any(string.IsNullOrWhiteSpace))
                    errors.Add($"Повреждены варианты названия {key} / {code}");
            }
            foreach(var copy in record.GetProperty("copies").EnumerateArray())
            {
                string alias=copy.GetProperty("key").GetString()!;
                if(!Check(alias))continue;
                foreach(string code in codes)
                    if(rows[key].TryGetProperty(code,out var original) && rows[alias].TryGetProperty(code,out var cell) &&
                        cell.GetString()!=original.GetString()+copy.GetProperty("suffix").GetString())
                        errors.Add($"Разные названия модели {group.Name} / {code} / {key} и {alias}");
            }
        }
        foreach(string key in rows.Keys)
        {
            bool item=key.StartsWith("Remains.Items/weapon:",StringComparison.Ordinal);
            if(item && !contexts.Contains(key) && key.EndsWith("/description",StringComparison.Ordinal))
                errors.Add("Нет контекста карточки оружия "+key);
            if((item && key.EndsWith("/name",StringComparison.Ordinal) ||
                key.StartsWith("Remains.Original/weapon:",StringComparison.Ordinal)) && !linked.Contains(key))
                errors.Add("Оружие вне группы перевода "+key);
        }
    }

    // В японских названиях встречаются полноширинные цифры.
    static string Numbers(string value)=>string.Join(" ",Regex.Matches(value.Normalize(System.Text.NormalizationForm.FormKC),@"\d+").Select(m=>m.Value));
    static string Markers(string value)=>string.Join(" ",Regex.Matches(value,@"#\d+|@\d+|\[br\]").Select(m=>m.Value).Order());

    // PipPage.setTopText substitutes bindings first, then splits the remaining @ into commands.
    static string PipMarkers(string value,bool category)
    {
        var prefix=category ? Regex.Match(value,@"^[A-Z] ").Value : "";
        return prefix+string.Join("|",Regex.Split(value,@"@(?![0-9])")
            .Select(part=>string.IsNullOrWhiteSpace(part) ? "<empty>" : Markers(part)));
    }

    static void CheckTrials(string dir,JsonElement data,Dictionary<string,string> keys,HashSet<string> contexts,List<string> errors)
    {
        if(!data.TryGetProperty("trials",out var bindings))
        {
            errors.Add("Нужна новая выгрузка из Unity с привязками испытаний.");
            return;
        }
        using var catalog=JsonDocument.Parse(File.ReadAllText(Path.Combine(dir,"Resources","Content","room-trials.json")));
        var pending=bindings.EnumerateObject().Select(pair=>pair.Name).ToHashSet(StringComparer.Ordinal);
        foreach(var trial in catalog.RootElement.GetProperty("trials").EnumerateArray())
        {
            var id=trial.GetProperty("id").GetString()!;
            if(!pending.Remove(id))
            {
                errors.Add("Нет привязки испытания "+id);
                continue;
            }
            var item=bindings.GetProperty(id);
            var waves=trial.GetProperty("waves");
            int count=trial.GetProperty("targets").GetArrayLength()+waves.EnumerateArray().Sum(w=>w.GetProperty("units").GetArrayLength());
            if(item.GetProperty("count").GetInt32()!=count || item.GetProperty("waves").GetInt32()!=waves.GetArrayLength())
                errors.Add("Изменились цели или волны испытания "+id);
            foreach(string role in new[]{"title","region","goal","hint","clue"})
            {
                if(!item.TryGetProperty(role,out var field))
                {
                    errors.Add($"Нет поля испытания {id}/{role}");
                    continue;
                }
                string? key=field.GetString();
                if(key==null && role is ("hint" or "clue"))continue;
                if(key==null || !keys.ContainsKey(key) || !contexts.Contains(key))
                    errors.Add($"Нет строки или контекста испытания {id}/{role} {key}");
                else if(role=="title" && key!=$"Remains.Original/map:{id}[0]/n[0]" ||
                    role=="region" && !key.StartsWith("Remains.Original/map:",StringComparison.Ordinal) ||
                    role is ("goal" or "hint" or "clue") && !key.StartsWith($"Remains.Original/map:{id}[0]/",StringComparison.Ordinal)
                        && !(role=="goal" && key.StartsWith("Remains.UI/trial.goal.",StringComparison.Ordinal)))
                    errors.Add($"Чужая строка испытания {id}/{role} {key}");
            }
        }
        foreach(string id in pending)errors.Add("Нет испытания из выгрузки "+id);
    }

    static void CheckOriginalTables(string dir,JsonElement data,string[] codes,HashSet<string> contexts,List<string> errors)
    {
        // Check the source inventory too. A missing shared key would otherwise vanish from all languages together.
        using var pack=JsonDocument.Parse(File.ReadAllText(Path.Combine(dir,"Editor","LocalizationSources","ru.json")));
        var rows=data.GetProperty("rows").EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value);
        void Check(string key,string markers,string kind="эффекта",bool? pipCategory=null)
        {
            if(!contexts.Contains(key))errors.Add($"Нет контекста {kind} {key}");
            if(!rows.TryGetValue(key,out var row)){errors.Add($"Нет строки {kind} {key}");return;}
            foreach(string code in codes)
            {
                if(!row.TryGetProperty(code,out var cell))continue;
                string value=cell.GetString()??"";
                if((pipCategory is bool category ? PipMarkers(value,category) : Markers(value))!=markers)
                    errors.Add($"Изменены параметры {kind} {key} / {code}");
            }
        }
        foreach(var language in pack.RootElement.GetProperty("languages").EnumerateArray())
        foreach(var entry in language.GetProperty("entries").EnumerateArray())
        {
            string key=entry.GetProperty("key").GetString()!;
            if(key.StartsWith("pip:",StringComparison.Ordinal))
            {
                string ru=entry.GetProperty("russian").GetString()!;
                bool category=Regex.IsMatch(ru,@"^[A-Z] ");
                Check("Remains.Original/"+key,PipMarkers(ru,category),"ПипБака",category);
            }
            else if(key.StartsWith("map:",StringComparison.Ordinal) || key is "info:closeProb[0]/n[0]" or "info:loc[0]/n[0]")
                Check("Remains.Original/"+key,Markers(entry.GetProperty("russian").GetString()!),"навигации");
            else if(key=="gui:infosats[0]/n[0]")
                Check("Remains.Original/"+key,PipMarkers(entry.GetProperty("russian").GetString()!,false),"команд З.П.С.",false);
            else if(key.StartsWith("key:",StringComparison.Ordinal) || key.StartsWith("advice[",StringComparison.Ordinal))
                Check("Remains.Original/"+key,Markers(entry.GetProperty("russian").GetString()!),"управления или совета");
            else if(key.StartsWith("obj:",StringComparison.Ordinal) || key.StartsWith("info:",StringComparison.Ordinal) ||
                key.StartsWith("gui:",StringComparison.Ordinal))
                Check("Remains.Original/"+key,Markers(entry.GetProperty("russian").GetString()!),"взаимодействия");
            else if(key.StartsWith("unit:",StringComparison.Ordinal))
                Check("Remains.Original/"+key,Markers(entry.GetProperty("russian").GetString()!),"персонажа или существа");
            else if(key.StartsWith("eff:",StringComparison.Ordinal))
                Check("Remains.Original/"+key,Markers(entry.GetProperty("russian").GetString()!));
        }
        Check("Remains.UI/unity/items/drunk4","#1 #2 #3 #4 #5");
    }

    static void CheckItems(JsonElement data,string[] codes,HashSet<string> contexts,List<string> errors)
    {
        if(!data.TryGetProperty("itemTitles",out var titles))
        {
            errors.Add("Нужна новая выгрузка из Unity с названиями предметов.");
            return;
        }
        var rows=data.GetProperty("rows").EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value);
        var linked=new HashSet<string>();
        foreach(var weapon in data.GetProperty("weapons").EnumerateObject())
        foreach(var record in weapon.Value.EnumerateArray())
        foreach(var copy in record.GetProperty("copies").EnumerateArray())
            linked.Add(copy.GetProperty("key").GetString()!);
        foreach(var title in titles.EnumerateObject())
        {
            if(!linked.Add(title.Name))errors.Add("Повтор связи названия "+title.Name);
            var parts=title.Value.EnumerateArray().Select(p=>p.GetString()!).ToArray();
            if(parts.Length is not (1 or 4) || !rows.TryGetValue(title.Name,out var target) ||
                !rows.ContainsKey(parts[0]) || parts.Length==4 && !rows.ContainsKey(parts[2]))
            {
                errors.Add("Не хватает частей названия "+title.Name);
                continue;
            }
            foreach(string code in codes)
            {
                string? Read(string key)=>rows[key].TryGetProperty(code,out var text)?text.GetString():null;
                string? expected=Read(parts[0]);
                if(parts.Length==4)expected+=parts[1]+Read(parts[2])+parts[3];
                if(!target.TryGetProperty(code,out var value) || expected!=value.GetString())
                    errors.Add($"Расхождение названия {title.Name} / {code}, источники {string.Join(" ",parts)}");
            }
        }
        foreach(var (key,row) in rows)
        {
            if(key.StartsWith("Remains.Items/",StringComparison.Ordinal) ||
                key.StartsWith("Remains.Original/item:",StringComparison.Ordinal) ||
                key.StartsWith("Remains.Original/armor:",StringComparison.Ordinal) ||
                key.StartsWith("Remains.Original/pip:ammomod_",StringComparison.Ordinal) ||
                key.StartsWith("Remains.Original/pip:am_",StringComparison.Ordinal) ||
                key is "Remains.Original/pip:recipe[0]/n[0]" or "Remains.Original/pip:scheme1[0]/n[0]")
            {
                if(!contexts.Contains(key))errors.Add("Нет контекста предмета "+key);
                const string item="Remains.Items/item:";
                if(key.EndsWith("/name",StringComparison.Ordinal) && !linked.Contains(key) &&
                    (key.StartsWith("Remains.Items/armor.",StringComparison.Ordinal) ||
                     key.StartsWith(item,StringComparison.Ordinal) && rows.ContainsKey("Remains.Items/"+key[item.Length..])))
                    errors.Add("Нет связи с названием предмета "+key);
                string source=Markers(row.GetProperty("ru").GetString()!);
                foreach(string code in codes)
                    if(row.TryGetProperty(code,out var cell) && Markers(cell.GetString()??"")!=source)
                        errors.Add($"Изменены параметры предмета {key} / {code}");
            }
        }
    }

    public static int Run(string root,string snapshot)
    {
        var dir=Path.Combine(root,"RemainsUnity","Assets","Remains");
        var debt=Path.Combine(root,"Tools","LocalizationSourceScan","legacy-literals.txt");
        var known=File.ReadAllLines(debt).GroupBy(x=>x).ToDictionary(g=>g.Key,g=>g.Count());
        using var doc=JsonDocument.Parse(File.ReadAllText(snapshot));
        var data=doc.RootElement;
        string folder=Path.GetDirectoryName(Path.GetFullPath(snapshot))!;
        var missing=new List<string>();
        var errors=new List<string>();
        var codes=data.GetProperty("codes").EnumerateArray().Select(c=>c.GetString()!).ToArray();
        var active=new HashSet<string>();
        foreach(var scene in data.GetProperty("scenes").EnumerateObject())
        {
            if(scene.Value.GetProperty("title").GetString() is string title)active.Add(title);
            foreach(var line in scene.Value.GetProperty("lines").EnumerateArray())active.Add(line.GetProperty("key").GetString()!);
        }
        var plainQuestKeys=new HashSet<string>();
        foreach(var quest in data.GetProperty("quests").EnumerateObject())
        {
            plainQuestKeys.Add(quest.Value.GetProperty("title").GetString()!);
            foreach(var line in quest.Value.GetProperty("lines").EnumerateArray())
            {
                string key=line.GetProperty("key").GetString()!;
                if(!line.TryGetProperty("description",out _))plainQuestKeys.Add(key);
                active.Add(key);
            }
        }
        active.UnionWith(plainQuestKeys);
        var speech=SpeechKeys(dir).ToHashSet(StringComparer.Ordinal);
        var contexts=data.GetProperty("contexts").EnumerateObject()
            .Where(p=>!string.IsNullOrWhiteSpace(p.Value.GetString())).Select(p=>p.Name).ToHashSet(StringComparer.Ordinal);
        var keys=data.GetProperty("rows").EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value.GetProperty("ru").GetString()!);
        foreach(string key in keys.Keys)
            if(!contexts.Contains(key))errors.Add("Нет общего комментария "+key);
        CheckWeapons(data,codes,contexts,errors);
        CheckItems(data,codes,contexts,errors);
        CheckOriginalTables(dir,data,codes,contexts,errors);
        CheckTrials(dir,data,keys,contexts,errors);
        foreach(string key in active)
            if(!contexts.Contains(key))errors.Add("Нет контекста сцены или задания "+key);
        foreach(string key in speech)
        {
            if(!keys.ContainsKey(key))errors.Add("Нет фоновой реплики "+key);
            if(!contexts.Contains(key))
                errors.Add("Нет контекста фоновой реплики "+key);
        }
        foreach(var row in data.GetProperty("rows").EnumerateObject())
        {
            if(row.Name.StartsWith("Remains.Original/txt:",StringComparison.Ordinal) &&
                !active.Contains(row.Name) && !contexts.Contains(row.Name))
                errors.Add("Нет контекста сообщения оригинала "+row.Name);
            string source=row.Value.GetProperty("ru").GetString()??"";
            string signature=Signature(source);
            var slot=Regex.Match(row.Name,@"^Remains\.Original/key:key(?:Weapon|Spell)(\d+)\[");
            foreach(string code in codes)
            {
                string address=code+" "+row.Name;
                if(!row.Value.TryGetProperty(code,out var cell) || string.IsNullOrWhiteSpace(cell.GetString()))
                {
                    missing.Add(address);
                    errors.Add("Нет перевода "+address);
                }
                else if(!row.Name.StartsWith("Remains.Original/") && Signature(cell.GetString()!)!=signature)
                    errors.Add("Изменены параметры "+address);
                else if(row.Name.StartsWith("Remains.UI/unity/items/",StringComparison.Ordinal) && Markers(source)!=Markers(cell.GetString()!))
                    errors.Add("Изменены подстановки предмета "+address);
                else if(slot.Success && Numbers(cell.GetString()!)!=slot.Groups[1].Value)
                    errors.Add("Изменён номер быстрой ячейки "+address);
                else if(speech.Contains(row.Name) && !SpeechMatches(source,cell.GetString()!))
                    errors.Add("Изменено имя игрока или повреждены формы фоновой реплики "+address);
                else if(plainQuestKeys.Contains(row.Name) && cell.GetString()!.Contains('|'))
                    errors.Add("Разделитель вариантов в заголовке или цели задания "+address);
                else if(active.Contains(row.Name) && !DialogueMatches(source,cell.GetString()!))
                    errors.Add("Изменены подстановки или повреждены варианты диалога "+address);
            }
        }
        File.WriteAllLines(Path.Combine(folder,"missing.txt"),missing);
        foreach(string key in active)
            if(!keys.ContainsKey(key))errors.Add("Нет строки сцены "+key);
        using var guide=JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(debt)!,"context-guide.json")));
        var assigned=new HashSet<string>();
        foreach(var group in guide.RootElement.GetProperty("interactions").EnumerateObject())
        foreach(var item in group.Value.GetProperty("keys").EnumerateArray())
        {
            string key=item.GetString()!;
            if(!assigned.Add(key))errors.Add("Повтор строки взаимодействия "+key);
            if(!contexts.Contains(key))errors.Add("Нет комментария взаимодействия "+key);
            if(!data.GetProperty("rows").TryGetProperty(key,out var row)){errors.Add("Нет строки взаимодействия "+key);continue;}
            if(!key.StartsWith("Remains.Original/gui:end_",StringComparison.Ordinal))continue;
            int names=Regex.Matches(keys[key],"@lp").Count;
            foreach(string code in codes)
            {
                if(!row.TryGetProperty(code,out var cell))continue;
                int expected=group.Value.TryGetProperty("nameUses",out var uses) && uses.TryGetProperty(key,out var counts) &&
                    counts.TryGetProperty(code,out var count)?count.GetInt32():names;
                if(Regex.Matches(cell.GetString()??"","@lp").Count!=expected)
                    errors.Add($"Изменено число упоминаний героя {code} {key}");
            }
        }
        foreach(var note in data.GetProperty("contexts").EnumerateObject())
            if(!keys.ContainsKey(note.Name))errors.Add("Нет ключа заметки переводчика "+note.Name);
        foreach(var note in guide.RootElement.GetProperty("scenes").EnumerateObject())
            if(!data.GetProperty("scenes").TryGetProperty(note.Name,out _))errors.Add("Нет сцены из заметок переводчика "+note.Name);
        foreach(string issue in errors.Take(15))Console.WriteLine(issue);
        Console.WriteLine($"Строк без перевода {missing.Count}, блокирующих ошибок таблиц {errors.Count}.");
        var all=new List<Finding>();
        foreach(var file in Directory.EnumerateFiles(dir,"*.cs",SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string path=Path.GetRelativePath(dir,file).Replace('\\','/');
            if(path.StartsWith("Editor/") || path.StartsWith("Diagnostics/") ||
               path.StartsWith("Runtime/") && Path.GetFileName(path).Contains("Probe"))continue;
            all.AddRange(Scan(path,File.ReadAllText(file),keys));
        }
        var changes=all.Where(f=>{
            if(f.Id=="invalid" || !known.TryGetValue(f.Id,out var n) || n<=0)return true;
            known[f.Id]=n-1;
            return false;
        }).ToList();
        File.WriteAllLines(Path.Combine(folder,"literals.txt"),all.Select(f=>f.Where+" "+f.Text));
        foreach(var issue in changes.Take(20))Console.WriteLine(issue.Where+" "+issue.Text);
        Console.WriteLine($"Проверка текстов игры. Старых мест {all.Count-changes.Count}, нарушений {changes.Count}.");
        return changes.Count==0 && errors.Count==0?0:1;
    }
}
