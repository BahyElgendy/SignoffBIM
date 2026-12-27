using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SignoffBIM.Core;

int failed = 0;
void Check(string name, bool ok) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}"); if (!ok) failed++; }
List<MarkProblem> Plan(bool unique, params string?[] marks) => // duplicates optional, missing always on
    MarkPlanner.Plan(marks.Select((m, i) => new MarkItem(i + 1, m)), "C-", unique, true);

Check("clean marks give no problems", Plan(true, "C-001", "C-002").Count == 0);
var p = Plan(true, "C-005", "C-005", "C-005");
Check("first duplicate keeps its mark", p.Count == 2 && p.All(x => x.Id != 1 && x.IsDuplicate));
Check("proposals are unique", p.Select(x => x.Proposed).Distinct().Count() == 2);
p = Plan(true, null, "C-001", "  ", "C-002");
Check("proposal avoids marks later in the list", p.Select(x => x.Proposed).SequenceEqual(new[] { "C-003", "C-004" }));
Check("duplicates ignore case and spaces", Plan(true, "c-9", " C-9 ").Count == 1);
Check("shared marks allowed when not unique", Plan(false, "B1", "B1").Count == 0);
Check("missing still reported when not unique", Plan(false, "B1", "B1", "").Count == 1);
Check("more than 999 elements", MarkPlanner.Plan(Enumerable.Range(1, 1200).Select(i => new MarkItem(i, "")), "C-", true, true).Last().Proposed == "C-1200");

Check("missing marks ignored when only duplicates wanted", MarkPlanner.Plan(new[] { new MarkItem(1, ""), new MarkItem(2, "A"), new MarkItem(3, "A") }, "C-", true, false).Single().Id == 3);

var unsure = new CheckResult { Requirement = RuleSet.Parse("{\"requirements\":[{\"title\":\"t\",\"check\":\"warnings\"}]}").Requirements[0], Issues = new(), NotJudged = "Because." };
Check("a check that cannot judge is MANUAL, never PASS", unsure.Status == "MANUAL" && unsure.Note == "Because." && CheckResult.Verdict(new[] { unsure }).Contains("1 to confirm"));

MarkItem InOption(long id, string mark, long option) => new(id, mark, OptionSet: 7, Option: option);
Check("alternatives in one option set may repeat a mark", MarkPlanner.Plan(new[] { InOption(1, "A", 1), InOption(2, "A", 2) }, "C-", true, true).Count == 0);
Check("a mark repeated inside one option is a duplicate", MarkPlanner.Plan(new[] { InOption(1, "A", 1), InOption(2, "A", 1) }, "C-", true, true).Single().Id == 2);
Check("a mark repeated in the main model and an option is a duplicate", MarkPlanner.Plan(new[] { new MarkItem(1, "A"), InOption(2, "A", 1), InOption(3, "A", 2) }, "C-", true, true).Count == 2);
Check("a mark repeated in two option sets is a duplicate", MarkPlanner.Plan(new[] { InOption(1, "A", 1), new MarkItem(2, "A", OptionSet: 8, Option: 3) }, "C-", true, true).Count == 1);
Check("a clash with a mark that cannot be changed is found", MarkPlanner.Plan(new[] { new MarkItem(1, "A", true, 7, 1), new MarkItem(2, "A", true), InOption(3, "A", 2) }, "C-", true, true).Select(p => (p.Id, p.Proposed)).SequenceEqual(new[] { (2L, ""), (3L, "C-001") }));
Check("an empty mark in an option is found", MarkPlanner.Plan(new[] { InOption(1, "", 2) }, "C-", false, true).Count == 1);

var both = new[] { new MarkItem(1, "A"), new MarkItem(2, "A"), new MarkItem(3, "") };
var shared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
var twoChecks = MarkPlanner.Plan(both, "C-", true, false, shared).Concat(MarkPlanner.Plan(both, "C-", false, true, shared)).Select(x => x.Proposed).ToList();
Check("two checks never propose the same mark", twoChecks.Count == 2 && twoChecks.Distinct().Count() == 2);
p = MarkPlanner.Plan(new[] { new MarkItem(1, "A"), new MarkItem(2, "A", Locked: true) }, "C-", true, true);
Check("a grouped element keeps the mark, the free one is renumbered", p.Single().Id == 1);
p = MarkPlanner.Plan(new[] { new MarkItem(1, "A", Locked: true), new MarkItem(2, "A", Locked: true) }, "C-", true, true);
Check("a grouped duplicate is reported with no proposal", p.Single().Proposed == "");

string rulesDir = Path.Combine(AppContext.BaseDirectory, "rules");
int suppliedCount = Directory.GetFiles(rulesDir, "*.json").Length;
string userDir = Path.Combine(Path.GetTempPath(), "SignoffBIMTests-" + Guid.NewGuid().ToString("N"));
var library = new RuleLibrary(rulesDir, userDir);
Check("supplied rules listed before any user folder exists", library.Names().Count == suppliedCount && !Directory.Exists(userDir));
Check("supplied file used until edited", library.PathOf("Office standard").StartsWith(rulesDir));
string suppliedText = File.ReadAllText(library.PathOf("Office standard")), mine = library.PathToEdit("Office standard");
Check("editing makes a copy in the user's folder", mine.StartsWith(userDir) && File.ReadAllText(mine) == suppliedText);
File.WriteAllText(mine, "edited");
Check("editing again keeps the user's changes", File.ReadAllText(library.PathToEdit("Office standard")) == "edited");
Check("user's file wins, listed once", library.PathOf("Office standard") == mine && library.Names().Count == suppliedCount);
Check("supplied file unchanged by editing", File.ReadAllText(Path.Combine(rulesDir, "Office standard.json")) == suppliedText);
File.WriteAllText(Path.Combine(userDir, "My client.json"), "{}");
Check("user's own new file is listed", library.Names().Contains("My client"));
string started = library.Create("New \"client\"".Replace("\"", "'"));
Check("a new rule file is valid and named after the client", RuleSet.Load(started).Name == "New 'client'" && library.Names().Contains("New 'client'"));
bool refused = false;
try { library.Create("office STANDARD"); } catch (IOException) { refused = true; }
Check("a new file never replaces or hides another", refused);
Check("dots in a new rule file's name are kept", RuleLibrary.NameFrom(@"C:\x\Client v1.2") == "Client v1.2" && RuleLibrary.NameFrom(@"C:\x\Client v1.2.json") == "Client v1.2"
    && File.Exists(library.Create("Client v1.2")) && library.Names().Contains("Client v1.2") && library.PathOf("Client v1.2").EndsWith("Client v1.2.json"));
string starter = File.ReadAllText(library.PathOf("Client v1.2"));
Check("a new rule file names every check", Enum.GetNames<CheckKind>().All(k => starter.Contains(char.ToLower(k[0]) + k[1..])));
var userFolder = new DirectoryInfo(userDir);
var access = userFolder.GetAccessControl();
var noReading = new System.Security.AccessControl.FileSystemAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User!,
    System.Security.AccessControl.FileSystemRights.ListDirectory, System.Security.AccessControl.AccessControlType.Deny);
access.AddAccessRule(noReading);
userFolder.SetAccessControl(access);
try { Check("a folder that cannot be read is explained, and the supplied files still listed", library.Names().Contains("Office standard") && library.Problem.Contains(userDir)); }
finally { access.RemoveAccessRule(noReading); userFolder.SetAccessControl(access); }
Check("the explanation goes when the folder can be read again", library.Names().Contains("My client") && library.Problem == "");
Directory.Delete(userDir, true);

var profiles = Directory.GetFiles(rulesDir, "*.json").ToDictionary(f => Path.GetFileNameWithoutExtension(f), f => RuleSet.Load(f));
Check("every supplied rule file loads", profiles.Count == suppliedCount && suppliedCount >= 3);
Check("OC San table has all its lines", profiles["OC San - Appendix E"].Requirements.Count == 15);
int Automatic(string file) => profiles[file].Requirements.Count(r => r.Check != CheckKind.Manual);
Check("OC San: 8 of 15 are checked", Automatic("OC San - Appendix E") == 8);
Check("UMass: 9 of 13 are checked", Automatic("UMass Chan - Final submission") == 9 && profiles["UMass Chan - Final submission"].Requirements.Count == 13);
Requirement Line(string file, string title) => profiles[file].Requirements.Single(r => r.Title == title);
Check("supplied files use the right new check for each title", Line("OC San - Appendix E", "Each link is on its own workset").Check == CheckKind.LinkWorksets
    && Line("OC San - Appendix E", "Levels and grids are copy/monitored") is { Check: CheckKind.CopyMonitored } copied && copied.Targets.SequenceEqual(new[] { "levels", "grids" })
    && Line("UMass Chan - Final submission", "Unused families purged").Check == CheckKind.UnusedFamilies && Line("UMass Chan - Final submission", "Empty elevation tags purged").Check == CheckKind.EmptyElevationTags);
var office = profiles["Office standard"];
Check("placeholder counts as blank", office.IsBlank("Author") && office.IsBlank(" checker ") && office.IsBlank(null) && !office.IsBlank("BA"));
Check("working views ignored", office.IsIgnoredView("wip - test") && office.IsIgnoredView("{3D}") && !office.IsIgnoredView("Level 1"));

Check("spaces around a placeholder do not matter", RuleSet.Parse("{\"placeholderValues\":[\" TBC \"],\"requirements\":[{\"title\":\"t\",\"check\":\"manual\"}]}") is var spaced && spaced.IsBlank("TBC") && spaced.IsBlank("tbc ") && !spaced.IsBlank("TBCD"));
var partly = profiles.Values.SelectMany(f => f.Requirements).Where(r => r.PartlyChecked).Select(r => r.Title).ToList();
Check("supplied rules that cover only part are marked", partly.Contains("Unused model views removed") && partly.Contains("Views not on sheets purged") && partly.Contains("No imported CAD in the design"));
Check("client rules never claim more than the check covers", profiles.Where(p => p.Key != "Office standard").SelectMany(p => p.Value.Requirements)
    .Where(r => r.Check is CheckKind.ImportedCad or CheckKind.ViewsNotOnSheets).All(r => r.PartlyChecked));

bool Matches(string text, params string[] patterns) => new WarningMatcher(new RuleSet(), new Requirement { Match = patterns.ToList() }).Matches(text);
var umass = profiles["UMass Chan - Final submission"].Requirements[0].Match.ToArray();
Check("UMass: any duplicate value", Matches("Elements have duplicate 'Number' values.", umass) && Matches("Elements have duplicate 'Engineering Type' values.", umass));
Check("UMass: duplicate mark, any quotes", new[] { "Elements have duplicate 'Mark' values.", "Elements have duplicate \"Type Mark\" values.", "Elements have duplicate \u2018Mark\u2019 values." }.All(t => Matches(t, umass)));
Check("UMass: room and overlap warnings", Matches("Multiple Rooms are in the same enclosed region.", umass) && Matches("Highlighted walls overlap.", umass));
Check("UMass: unrelated warning ignored", !Matches("Beam is slightly off axis and may cause inaccuracies.", umass));
Check("no patterns means every warning", Matches("anything"));
var culture = System.Globalization.CultureInfo.CurrentCulture;
System.Globalization.CultureInfo.CurrentCulture = new("tr-TR");
Check("patterns work the same on a Turkish computer", Matches("INSULATION is missing", "insulation") && Matches("insulation", "INSULATION"));
System.Globalization.CultureInfo.CurrentCulture = culture;

string Mistakes(string json, HashSet<string>? known = null)
{
    string file = Path.Combine(Path.GetTempPath(), $"SignoffBIM-{Guid.NewGuid():N}.json");
    File.WriteAllText(file, json);
    try { RuleSet.Load(file, known); return ""; }
    catch (InvalidDataException e) { return e.Message.Contains(Path.GetFileName(file)) ? e.Message : "NO FILE NAME " + e.Message; }
    finally { File.Delete(file); }
}
string One(string requirement) => Mistakes("{\n\"requirements\":[\n" + requirement + "\n]}"); // the requirement is on line 3
void Explains(string name, string requirement, params string[] words)
{
    string said = One(requirement);
    Check($"mistake explained: {name}", said.Contains("Line 3: ") && words.All(said.Contains));
}
Check("valid minimal rule accepted", One("{\"title\":\"t\",\"check\":\"importedCad\"}") == "");
Check("capitals, notes and a last comma are allowed", One("{\"Title\":\"t\",\"check\":\"ImportedCad\",}, // note") == "");
Explains("misspelt check", "{\"title\":\"t\",\"check\":\"importCad\"}", "no check called \"importCad\"", "Did you mean \"importedCad\"?");
Explains("misspelt setting", "{\"title\":\"t\",\"check\":\"warnings\",\"maxx\":5}", "\"maxx\"", "Did you mean \"max\"?");
Explains("setting the check does not use", "{\"title\":\"t\",\"check\":\"groups\",\"match\":[\"a\"]}", "\"groups\" does not use \"match\"");
Explains("max on a yes/no check", "{\"title\":\"t\",\"check\":\"worksharing\",\"max\":1}", "does not use \"max\"");
Explains("setting given twice", "{\"title\":\"t\",\"check\":\"groups\",\"check\":\"manual\"}", "given twice");
Explains("no check", "{\"title\":\"t\"}", "'t' needs a \"check\"");
Explains("no title", "{\"check\":\"groups\"}", "needs a \"title\"");
Explains("no marks", "{\"title\":\"t\",\"check\":\"missingMarks\"}", "needs \"marks\"");
Explains("empty list", "{\"title\":\"t\",\"check\":\"missingMarks\",\"marks\":[]}", "\"marks\" list is empty");
Explains("no parameter names", "{\"title\":\"t\",\"check\":\"requiredParameters\",\"parameters\":[{\"category\":\"OST_Sheets\",\"names\":[]}]}", "\"names\" list is empty");
Explains("no 3D view name", "{\"title\":\"t\",\"check\":\"view3dNamed\",\"name\":\" \"}", "\"name\" is empty");
Explains("unknown pin target", "{\"title\":\"t\",\"check\":\"pinned\",\"targets\":[\"walls\"]}", "\"walls\"", "\"grids\"");
Explains("links cannot be copy/monitored", "{\"title\":\"t\",\"check\":\"copyMonitored\",\"targets\":[\"links\"]}", "\"links\" cannot be used", "\"grids\"");
Explains("copy/monitor needs targets", "{\"title\":\"t\",\"check\":\"copyMonitored\"}", "'t' needs \"targets\"");
Explains("unused families use no targets", "{\"title\":\"t\",\"check\":\"unusedFamilies\",\"targets\":[\"levels\"]}", "does not use \"targets\"");
Explains("elevation tags use no name", "{\"title\":\"t\",\"check\":\"emptyElevationTags\",\"name\":\"x\"}", "does not use \"name\"");
Explains("link worksets use no targets", "{\"title\":\"t\",\"check\":\"linkWorksets\",\"targets\":[\"links\"]}", "does not use \"targets\"");
Explains("max in quotes", "{\"title\":\"t\",\"check\":\"warnings\",\"max\":\"5\"}", "whole number");
Explains("negative max", "{\"title\":\"t\",\"check\":\"warnings\",\"max\":-1}", "whole number");
Explains("text instead of a list", "{\"title\":\"t\",\"check\":\"warnings\",\"match\":\"a\"}", "square brackets");
Explains("empty value", "{\"title\":null,\"check\":\"groups\"}", "must be text in quotes");
Explains("bad pattern", "{\"title\":\"t\",\"check\":\"warnings\",\"match\":[\"(\"]}", "not a valid pattern");
Explains("one backslash before b", "{\"title\":\"t\",\"check\":\"warnings\",\"match\":[\"\\brooms\"]}", "written twice");
Explains("one backslash before w", "{\"title\":\"t\",\"check\":\"warnings\",\"match\":[\"\\wrooms\"]}", "written twice");
Explains("category without OST_", "{\"title\":\"t\",\"check\":\"missingMarks\",\"marks\":[{\"category\":\"Walls\"}]}", "not a Revit category name");
Check("mistake explained: misspelt category", Mistakes("{\"requirements\":[{\"title\":\"t\",\"check\":\"missingMarks\",\"marks\":[{\"category\":\"OST_StructralColumns\"}]}]}",
    new() { "OST_StructuralColumns", "OST_Walls" }).Contains("Did you mean \"OST_StructuralColumns\"?"));
Check("mistake explained: empty view prefix would ignore every view", Mistakes("{\"ignoreViewPrefixes\":[\"\"],\"requirements\":[{\"title\":\"t\",\"check\":\"manual\"}]}").Contains("empty item"));
Check("mistake explained: missing comma", Mistakes("{\n\"name\":\"a\"\n\"requirements\":[]}").Contains("Line 3: this cannot be read"));
Check("mistake explained: empty file, wrong shape, no requirements", Mistakes("").Contains("the file is empty") && Mistakes("[]").Contains("curly brackets") && Mistakes("{}").Contains("needs a \"requirements\"") && Mistakes("{\"requirements\":[]}").Contains("list is empty"));
string several = Mistakes("{\"requirements\":[\n{\"title\":\"a\",\"check\":\"x\"},\n{\"title\":\"b\"},\n{\"title\":\"c\",\"check\":\"groups\",\"oops\":1}]}");
Check("every mistake is listed at once, in order", several.IndexOf("Line 2:") is > 0 and var l2 && several.IndexOf("Line 3:") is var l3 && l3 > l2 && several.IndexOf("Line 4:") > l3);
Check("a long list of mistakes is shortened", Mistakes("{\"requirements\":[" + string.Join(",", Enumerable.Repeat("{\"title\":\"t\"}", 25)) + "]}").Contains("... and 15 more."));
Check("double quotes in a pattern match any quote style", Matches("duplicate \u2018Mark\u2019 values", "duplicate \"Mark\""));
string slowFile = Path.Combine(Path.GetTempPath(), $"SignoffBIM-{Guid.NewGuid():N}.json"), slow = "";
File.WriteAllText(slowFile, "{\"requirements\":[\n{\"title\":\"t\",\"check\":\"warnings\",\"match\":[\n\"plain\",\n\"^(a+)+$\"]}]}");
var slowRules = RuleSet.Load(slowFile);
File.Delete(slowFile);
var timer = System.Diagnostics.Stopwatch.StartNew();
var slowMatcher = new WarningMatcher(slowRules, slowRules.Requirements[0]);
try { for (int i = 0; i < 1000; i++) slowMatcher.Matches(new string('a', 20 + i % 2) + "!" + i); } catch (InvalidDataException e) { slow = e.Message; }
Check("slow patterns are stopped after 5 seconds in total", slow.Contains("too long") && timer.Elapsed.TotalSeconds is > 4 and < 8);
timer.Restart();
string stuck = "";
try { new WarningMatcher(slowRules, slowRules.Requirements[0]).Matches(new string('a', 60) + "!"); } catch (InvalidDataException e) { stuck = e.Message; }
Check("one endless match is stopped after a second", stuck.Contains("too long") && timer.Elapsed.TotalSeconds < 3);
var blame = new WarningMatcher(new RuleSet { FileName = "f" }, new Requirement { Title = "t", Match = { "^(a+)+$", "plain" }, MatchLines = { 7, 8 } });
string blamed = "";
try { for (int i = 0; i < 1000; i++) blame.Matches(new string('a', 20 + i % 2) + "!" + i); } catch (InvalidDataException e) { blamed = e.Message; }
Check("the slow pattern is named, not the one after it", blamed.Contains("Line 7"));
Check("the message names the file and line", slow.Contains(Path.GetFileName(slowFile)) && slow.Contains("Line 4: \"^(a+)+$\""));
Explains("a prefix that starts with a space", "{\"title\":\"t\",\"check\":\"missingMarks\",\"marks\":[{\"category\":\"OST_Walls\",\"prefix\":\" W-\"}]}", "starts with a space");
var names = Enumerable.Range(0, 1500).Select(i => $"OST_SomeCategoryName{i}").ToHashSet();
timer.Restart();
string huge = Mistakes("{\"requirements\":[" + string.Join(",", Enumerable.Range(0, 5000).Select(i => $"{{\"title\":\"t\",\"check\":\"missingMarks\",\"marks\":[{{\"category\":\"OST_Wrong{i}\",\"prefix\":\"\"}}]}}").Append("{\"title\":\"t\",\"check\":\"" + new string('x', 200000) + "\"}")) + "]}", names);
Check("a damaged rule file is refused quickly and briefly", huge.Contains("more.") && huge.Length < 5000 && timer.Elapsed.TotalSeconds < 3);
string bigFile = Path.Combine(Path.GetTempPath(), $"SignoffBIM-{Guid.NewGuid():N}.json"), big = "";
File.WriteAllText(bigFile, new string(' ', 1_000_001));
try { RuleSet.Load(bigFile); } catch (InvalidDataException e) { big = e.Message; }
File.Delete(bigFile);
Check("a file that is far too large is refused", big.Contains("larger than 1 MB"));
Explains("partly checked without a note", "{\"title\":\"t\",\"check\":\"importedCad\",\"partlyChecked\":true}", "needs a \"note\"");
Explains("partly checked in quotes", "{\"title\":\"t\",\"check\":\"importedCad\",\"note\":\"n\",\"partlyChecked\":\"yes\"}", "true or false");
Explains("partly checked on a manual line", "{\"title\":\"t\",\"check\":\"manual\",\"note\":\"n\",\"partlyChecked\":true}", "does not use \"partlyChecked\"");

string guide = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rule-files.md")).Replace("\r\n", "\n");
var examples = System.Text.RegularExpressions.Regex.Matches(guide, "```json\n(.*?)```", System.Text.RegularExpressions.RegexOptions.Singleline).Select(m => m.Groups[1].Value).ToList();
foreach (string example in examples)
{
    string said = example.TrimStart().StartsWith("{\n") ? Mistakes(example) : One(example);
    Check("guide example works: " + example.Trim().Split('\n')[0].Trim(), said == "");
}
foreach (string kind in new[] { "\"copyMonitored\",\"targets\":[\"levels\"]", "\"linkWorksets\"", "\"unusedFamilies\"", "\"emptyElevationTags\"" })
    Check($"every general setting works with {kind}", One($"{{\"title\":\"t\",\"check\":{kind},\"max\":2,\"clause\":\"1\",\"note\":\"n\",\"partlyChecked\":true}}") == "");
Check("guide covers every check", examples.Count > 0 && Enum.GetNames<CheckKind>().All(k => guide.Contains("`" + char.ToLower(k[0]) + k[1..] + "`")));

string help = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "help.html"));
Check("the help page covers every check", Enum.GetNames<CheckKind>().All(k => help.Contains("<code>" + char.ToLower(k[0]) + k[1..] + "</code>")));
Check("the help page needs no internet", !help.Contains("//") && !help.Contains("<script", StringComparison.OrdinalIgnoreCase));
List<string> jumps = Regex.Matches(help, "href=\"([^\"]*)\"").Select(m => m.Groups[1].Value).ToList();
Check("every link in the help page leads somewhere on it", jumps.Count > 0 && jumps.All(j => j.StartsWith('#') && help.Contains($"id=\"{j[1..]}\"")));

CheckResult Make(CheckKind kind, int found, int max) => new()
{
    Requirement = new Requirement { Title = "t", Check = kind, Max = max },
    Issues = Enumerable.Range(0, found).Select(_ => new Issue { Category = "", Element = "", Detail = "" }).ToList()
};
Check("99 warnings pass a limit of 'below 100'", Make(CheckKind.Warnings, 99, 99).Status == "PASS");
Check("100 warnings fail it", Make(CheckKind.Warnings, 100, 99).Status == "FAIL");
Check("yes/no check reads as words", Make(CheckKind.View3dNamed, 1, 0).Found == "No" && Make(CheckKind.View3dNamed, 0, 0).Found == "Yes");
Check("manual is never a pass", Make(CheckKind.Manual, 0, 0).Status == "MANUAL");
Check("verdict counts fails and manual items", CheckResult.Verdict(new[] { Make(CheckKind.Warnings, 1, 0), Make(CheckKind.Groups, 0, 0), Make(CheckKind.Manual, 0, 0) }) == "NOT READY: 1 of 2 automatic checks failed, 1 to confirm by hand");
Check("the heading is green only when everything was judged and passed",
    CheckResult.OverallOf(new[] { Make(CheckKind.Groups, 0, 0), Make(CheckKind.Warnings, 5, 9) }) == Overall.Passed
    && CheckResult.OverallOf(new[] { Make(CheckKind.Groups, 0, 0), Make(CheckKind.Manual, 0, 0) }) == Overall.ToConfirm
    && CheckResult.OverallOf(new[] { Make(CheckKind.Groups, 0, 0), unsure }) == Overall.ToConfirm
    && CheckResult.OverallOf(new[] { Make(CheckKind.Manual, 0, 0) }) == Overall.ToConfirm
    && CheckResult.OverallOf(Array.Empty<CheckResult>()) == Overall.ToConfirm
    && CheckResult.OverallOf(new[] { Make(CheckKind.Warnings, 1, 0), Make(CheckKind.Manual, 0, 0) }) == Overall.NotReady);
CheckResult[] mixed = { Make(CheckKind.Groups, 0, 0), Make(CheckKind.Manual, 0, 0), Make(CheckKind.Warnings, 1, 0), Make(CheckKind.Worksharing, 1, 0) };
Check("what needs work is listed first, otherwise in the order of the rule file", CheckResult.WorkFirst(mixed).SequenceEqual(new[] { mixed[2], mixed[3], mixed[1], mixed[0] }));
Check("clean verdict still lists manual items", CheckResult.Verdict(new[] { Make(CheckKind.Groups, 0, 0), Make(CheckKind.Manual, 0, 0) }) == "All 1 automatic checks passed, 1 to confirm by hand");

CheckResult Judge(int count, int max, string notJudged = "", bool partlyChecked = false) => new()
{
    Requirement = new Requirement { Title = "t", Check = CheckKind.RequiredParameters, Max = max, PartlyChecked = partlyChecked, Note = "N." }, NotJudged = notJudged,
    Issues = new() { new Issue { Category = "", Element = "", Detail = "", Count = count } }
};
Check("one row for 500 elements counts as 500", Judge(500, 5) is { Status: "FAIL", Found: "500 (max 5)" });
Check("a limit cannot hide what was not judged", Judge(3, 5, "None has it.").Status == "MANUAL" && Judge(3, 5).Status == "PASS");
Check("findings still fail when part was not judged", Judge(9, 5, "Some were not judged.").Status == "FAIL");
Check("partly checked: fails on findings, never passes", Judge(1, 0, partlyChecked: true).Status == "FAIL" && Judge(0, 0, partlyChecked: true) is { Status: "MANUAL", Found: "", Note: "Only partly checked. N." });
Check("a row for information does not count", Judge(0, 0).Status == "PASS");

var nothing = new CheckResult { Requirement = new Requirement { Title = "t", Check = CheckKind.MissingMarks, Note = "N." }, Issues = new(), Caution = "Nothing to check." };
Check("a pass with nothing to check says so", nothing.Status == "PASS" && nothing.Note == "Nothing to check. N." && nothing.Tip.Contains("Nothing to check."));

var info = new Issue { Category = "x", Element = "x", Detail = "x", Selected = true };
Check("unfixable issue cannot be ticked", !info.Selected);

Check("only partly checked requirements: the verdict says they were checked", CheckResult.Verdict(new[] { Judge(0, 0, partlyChecked: true) }) == "No automatic check covered everything, 1 to confirm by hand");
Check("only manual requirements: the verdict claims nothing", CheckResult.Verdict(new[] { Make(CheckKind.Manual, 0, 0) }) == "Nothing was checked automatically, 1 to confirm by hand");

FixResult Fix(long id, string after, string outcome, long afterId = -1) => new(new DateTime(2026, 12, 26, 9, 5, 7), id, "Column", FixKind.SetMark, "", after, outcome, afterId);
var log = new List<FixResult>();
FixLog.Add(log, new[] { Fix(1, "C-1", FixResult.Reverted), Fix(2, "C-2", "Skipped: in use by X"), Fix(3, "C-3", FixResult.Fixed) });
FixLog.Add(log, new[] { Fix(1, "C-1", FixResult.Fixed), Fix(2, "C-2", FixResult.Fixed), Fix(3, "C-9", FixResult.Fixed) });
Check("a fix made again is logged once", log.Count(r => r.ElementId == 1) == 1 && log.Single(r => r.ElementId == 1).IsFixed);
var reused = new List<FixResult> { Fix(1, "C-1", FixResult.Reverted) with { UniqueId = "old" } };
FixLog.Add(reused, new[] { Fix(1, "C-1", FixResult.Fixed) with { UniqueId = "new" } });
Check("two elements with the same id are both logged", reused.Count == 2);
Check("a skipped fix stays in the log", log.Count(r => r.ElementId == 2) == 2);
Check("two different changes to one element are both logged", log.Count(r => r.ElementId == 3) == 2);
Check("the summary counts what was not fixed", FixLog.Summary(log).Contains("skipped or failed") && FixLog.Summary(log.Where(r => r.IsFixed).ToList()).StartsWith("4 fixed. Ctrl+Z"));

System.Globalization.CultureInfo.CurrentCulture = new("ar-SA");
var when = new DateTime(2026, 12, 26, 14, 3, 0);
var infoSheet = new CheckInfo("Tower", when, "Client rules", "Summary of a document", "Client v1.2", true, "0.1.3");
var sheets = Report.Sheets(infoSheet, new[] { Make(CheckKind.Warnings, 2, 99), Make(CheckKind.Manual, 0, 0) }, log);
string Said(int sheet) => string.Join("\n", sheets[sheet].Rows.Select(r => string.Join("|", r)));
Check("dates are the same under the Hijri calendar", when.ToString("yyyy") != "2026" && Said(0).Contains("Checked|2026-12-26 14:03|") && Said(2).Contains("2026-12-26 09:05:07|") && Report.FileName(infoSheet) == "Tower - Client v1.2 2026-12-26 1403.xlsx");
System.Globalization.CultureInfo.CurrentCulture = culture;
Check("the report names the program, version and rule file", Said(0).Contains("SignoffBIM 0.1.3") && Said(0).Contains("Client v1.2.json (the user's own file)"));
Check("the report says when the rules were supplied", Report.Sheets(infoSheet with { IsUsersFile = false }, new[] { Make(CheckKind.Groups, 0, 0) }, log)[0].Rows.Any(r => $"{r[1]}".Contains("supplied with SignoffBIM")));
Check("the report repeats the results and the verdict", Said(0).StartsWith("PASS|t||2|99|\nMANUAL|t|") && Said(0).Contains("Overall|All 1 automatic checks passed, 1 to confirm by hand") && sheets[1].Rows.Count == 2);
var finding = new CheckResult { Requirement = new Requirement { Title = "Rule", Check = CheckKind.Warnings }, Issues = new()
{
    new Issue { Category = "Cat", Element = "El", Detail = "Det", Current = "Cur", Proposed = "Pro", ElementId = 7, AllIds = new[] { 7L, 8L } },
    new Issue { Category = "Model", Element = "Whole model", Detail = "Det" }
} };
Check("findings are under the right headings", Report.Sheets(infoSheet, new[] { finding }, log)[1] is var f && string.Join("|", f.Headers) == "Requirement|Category|Element|Problem|Current|Proposed|Element Id|All element Ids"
    && f.Rows.Select(r => string.Join("|", r)).SequenceEqual(new[] { "Rule|Cat|El|Det|Cur|Pro|7|7, 8", "Rule|Model|Whole model|Det||||" }));
Check("the fix log says what was done", Said(2).Contains("|1|Column|Set mark||C-1|Fixed"));

string ids = string.Join(", ", Enumerable.Range(1000000, 9000)), cell = XlsxWriter.CellText(ids);
int kept = cell.IndexOf(" ...");
Check("a cell that is too long is shortened and says so", ids.Length > 32767 && cell.Length <= 32767 && ids.StartsWith(cell[..kept]) && ids[kept] == ' ' && cell.EndsWith($"({ids.Length - kept} more characters left out)"));
Check("the longest cell Excel allows is kept", XlsxWriter.CellText(new string('x', 32767)).Length == 32767);
Check("an emoji is never cut in two", !XlsxWriter.CellText("x" + string.Concat(Enumerable.Repeat("\U0001F600", 20000))).Contains('\uFFFD') && XlsxWriter.CellText("a\U0001F600\u0001b") == "a\U0001F600b"
    && XlsxWriter.CellText("x" + string.Concat(Enumerable.Repeat("\U0001F600", 20000))).EnumerateRunes().All(r => r.Value != 0xFFFD));

string reports = Path.Combine(Path.GetTempPath(), "SignoffBIMReports-" + Guid.NewGuid().ToString("N")), report = Path.Combine(reports, "r.xlsx");
Directory.CreateDirectory(reports);
XlsxWriter.Write(report, sheets);
byte[] first = File.ReadAllBytes(report);
bool blocked = false;
using (File.Open(report, FileMode.Open, FileAccess.Read, FileShare.Read)) // as Excel holds it
    try { XlsxWriter.Write(report, sheets); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { blocked = true; }
Check("a failed export leaves the old report and nothing else", blocked && File.ReadAllBytes(report).SequenceEqual(first) && Directory.GetFiles(reports).Length == 1);
bool broken = false;
try { XlsxWriter.Write(report, new[] { sheets[0], null! }); } catch (NullReferenceException) { broken = true; }
Check("an export that stops half way leaves the old report", broken && File.ReadAllBytes(report).SequenceEqual(first) && Directory.GetFiles(reports).Length == 1);
XlsxWriter.Write(report, sheets);
Check("a new export replaces the old report", Directory.GetFiles(reports).Length == 1);
Directory.Delete(reports, true);

string path = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), $"SignoffBIM-{Guid.NewGuid():N}.xlsx");
XlsxWriter.Write(path, new[]
{
    new SheetData("Issues", new[] { "Id", "Text" }, new() { new object[] { 42L, "<Beam> & \"é\" サンプル\u0001" }, new object[] { 43L, "=1+1" } }, new[] { 10d, 40d }),
    new SheetData("Fix log", new[] { "A" }, new(), new[] { 10d })
});
Check("workbook written", new FileInfo(path).Length > 0);
if (args.Length == 0) File.Delete(path);
Console.WriteLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
return failed;
