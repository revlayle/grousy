using System.Text.RegularExpressions;

namespace Grousy.Compiler.Tests;

/// <summary>
/// The emulators skill (roadmap "The emulators skill", decision 2026-12-15): <c>.claude/skills/grousy-emulators/</c>,
/// a page per emulator and the screenshot and disk scripts, published with the plugin and the release download.
/// Nothing in it, or in the <c>grousy</c> skill, may depend on a file the release does not ship: no <c>tests/</c>
/// path and no install path (a drive letter). The <c>GROUSY_REAL</c> checks run the scripts from the skill's folder.
/// </summary>
public class EmulatorSkillTests
{
    private static readonly string Root = Path.GetDirectoryName(ValidationTests.FindRepositoryFolder("src"))!;
    private static readonly string Skills = Path.Combine(Root, ".claude", "skills");
    internal static readonly string Skill = Path.Combine(Skills, "grousy-emulators");

    private static readonly string[] Pages = ["SKILL.md", "vice.md", "altirra.md", "applewin.md", "mesen.md"];
    private static readonly string[] Scripts = ["altirra-shot.ps1", "applewin-shot.ps1", "apple2-disk.ps1", "mesen-shot.ps1"];

    /// <summary>A script of the skill, as the tests run it.</summary>
    internal static string Script(string name) => Path.Combine(Skill, "scripts", name);

    [Fact]
    public void The_skill_has_its_pages_and_scripts()
    {
        foreach (string page in Pages) Assert.True(File.Exists(Path.Combine(Skill, page)), $"{page} is missing");
        foreach (string script in Scripts) Assert.True(File.Exists(Script(script)), $"scripts/{script} is missing");
        string skill = File.ReadAllText(Path.Combine(Skill, "SKILL.md")).ReplaceLineEndings("\n");
        Assert.StartsWith("---\nname: grousy-emulators\ndescription: ", skill);
        foreach (string page in Pages[1..]) Assert.Contains($"`{page}`", skill);
    }

    /// <summary>Every page and script a page of either skill names (<c>`vice.md`</c>, <c>scripts/mesen-shot.ps1</c>,
    /// <c>../grousy-emulators/SKILL.md</c>) is there.</summary>
    [Theory]
    [InlineData("grousy")]
    [InlineData("grousy-emulators")]
    public void Every_page_and_script_the_skill_names_exists(string skill)
    {
        string folder = Path.Combine(Skills, skill);
        var missing = new List<string>();
        foreach (string page in Directory.GetFiles(folder, "*.md"))
        {
            foreach (Match m in Regex.Matches(File.ReadAllText(page), @"(?<![\w/.-])((?:\.\./[\w-]+/)?(?:scripts/)?[\w-]+\.(?:md|ps1))\b"))
            {
                string name = m.Groups[1].Value;
                if (name is "README.md" or "gaps.md" or "status.md" or "CLAUDE.md") continue;     // the repository's, not the skill's
                string path = name.EndsWith(".ps1") && !name.Contains('/') ? Path.Combine(Skill, "scripts", name) : Path.Combine(folder, name);
                if (!File.Exists(path)) missing.Add($"{Path.GetFileName(page)}: {name}");
            }
        }
        Assert.True(missing.Count == 0, "named but missing:\n" + string.Join("\n", missing.Distinct()));
    }

    /// <summary>The skills are published; <c>tests/</c> and install paths (<c>C:\AppleWin</c>) are not.</summary>
    [Theory]
    [InlineData("grousy")]
    [InlineData("grousy-emulators")]
    public void The_skill_names_no_tests_path_or_drive_letter(string skill)
    {
        var found = new List<string>();
        foreach (string file in Directory.GetFiles(Path.Combine(Skills, skill), "*", SearchOption.AllDirectories))
        {
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
                if (Regex.IsMatch(lines[i], @"\btests[/\\]|(?<![\w])[A-Za-z]:[\\/]"))
                    found.Add($"{Path.GetRelativePath(Skills, file)}:{i + 1}: {lines[i].Trim()}");
        }
        Assert.True(found.Count == 0, "a path the release does not ship:\n" + string.Join("\n", found.Take(20)));
    }

    /// <summary>The <c>grousy</c> skill's machine pages send the reader to the emulators skill.</summary>
    [Theory]
    [InlineData("SKILL.md")]
    [InlineData("atari.md")]
    [InlineData("apple2.md")]
    [InlineData("nes.md")]
    public void The_grousy_skill_links_to_the_emulators_skill(string page) =>
        Assert.Matches(@"\.\./grousy-emulators/[\w-]+\.md", File.ReadAllText(Path.Combine(Skills, "grousy", page)));

    /// <summary>The plugin carries every skill in <c>.claude/skills/</c>, and the release download copies both.</summary>
    [Fact]
    public void The_plugin_and_the_release_carry_the_skill()
    {
        Assert.Contains("\"./.claude/skills/\"", File.ReadAllText(Path.Combine(Root, ".claude-plugin", "plugin.json")));
        string workflow = File.ReadAllText(Path.Combine(Root, ".github", "workflows", "release.yml"));
        Assert.Contains("cp -r .claude/skills/grousy-emulators", workflow);
        Assert.Contains("skills/grousy-emulators/SKILL.md", workflow);
    }
}
