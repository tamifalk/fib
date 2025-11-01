using System.CommandLine;
using System.Text;
using System.IO;
using System.Linq;

// ----- הגדרות גלובליות -----
Dictionary<string, string[]> ExtensionsMap = new(StringComparer.OrdinalIgnoreCase)
{
    { "csharp", new[]{".cs"} },
    { "java", new[]{".java"} },
    { "python", new[]{".py"} },
    { "javascript", new[]{".js"} },
    { "typescript", new[]{".ts"} },
    { "cpp", new[]{".cpp", ".hpp", ".h"} },
    { "html", new[]{".html", ".htm"} },
    { "css", new[]{".css"} }
};

string[] ExcludeDirs = { "bin", "obj", "debug", "release" };

// ----- הגדרת אופציות bundle -----
var outputOption = new Option<FileInfo>(new[] { "--output", "-o" }, "File path and name")
{
    Arity = ArgumentArity.ZeroOrOne
};

var languageOption = new Option<string[]>(new[] { "--language", "-l" }, "Programming languages to include (comma-separated, or 'all')")
{
    IsRequired = true,
    AllowMultipleArgumentsPerToken = true
};

var noteOption = new Option<bool>(new[] { "--note", "-n" }, "Include code source note in the bundle file");
var sortOption = new Option<string>(new[] { "--sort", "-s" }, () => "name", "Sort order for bundled files: 'name' or 'type'");
var removeEmptyLinesOption = new Option<bool>(new[] { "--remove-empty-lines", "-r" }, "Remove empty lines from source code before bundling");
var authorOption = new Option<string[]>(new[] { "--author", "-a" }, "The author's name (can contain spaces)")
{
    AllowMultipleArgumentsPerToken = true
};

// ----- פקודת bundle -----
var bundleCommand = new Command("bundle", "Bundle code files to a single file");
bundleCommand.AddOption(languageOption);
bundleCommand.AddOption(outputOption);
bundleCommand.AddOption(noteOption);
bundleCommand.AddOption(sortOption);
bundleCommand.AddOption(removeEmptyLinesOption);
bundleCommand.AddOption(authorOption);

bundleCommand.SetHandler((string[] languages, FileInfo output, bool note, string sort, bool removeEmptyLines, string[] authorParts) =>
{
    try
    {
        // ----- ולידציה לשפות -----
        if (languages == null || languages.Length == 0)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("❌ Error: You must specify at least one language (or 'all').");
            Console.ResetColor();
            return;
        }

        var languageList = languages
            .SelectMany(l => l.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToArray();

        if (!new[] { "name", "type" }.Contains(sort.ToLower()))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("❌ Error: Invalid sort type. Use 'name' or 'type'.");
            Console.ResetColor();
            return;
        }

        string currentDirectory = Directory.GetCurrentDirectory();
        string outputPath = output?.FullName ?? Path.Combine(currentDirectory, "bundle.txt");

        var outputDir = Path.GetDirectoryName(outputPath);
        if (!Directory.Exists(outputDir))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("❌ Error: Output directory does not exist.");
            Console.ResetColor();
            return;
        }

        // ----- בדיקה אם הקובץ קיים כבר -----
        if (File.Exists(outputPath))
        {
            Console.Write($"❗ A file with the name '{Path.GetFileName(outputPath)}' already exists. Overwrite? (y/n): ");
            var answer = Console.ReadLine()?.Trim().ToLower();
            if (answer != "y")
            {
                Console.WriteLine("Operation cancelled. Please run the command again with a different output file name.");
                return;
            }
        }

        var allFiles = Directory.GetFiles(currentDirectory, "*.*", SearchOption.AllDirectories)
                                .Where(f => !ExcludeDirs.Any(d => f.Split(Path.DirectorySeparatorChar).Contains(d)))
                                .ToArray();

        if (allFiles.Length == 0)
        {
            Console.WriteLine("No files found in this directory.");
            return;
        }

        // ----- ולידציה לשפות -----
        var invalidLangs = languageList.Where(l => !ExtensionsMap.ContainsKey(l) && l.ToLower() != "all").ToArray();
        if (invalidLangs.Any())
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"❌ Error: Invalid language(s): {string.Join(", ", invalidLangs)}");
            Console.ResetColor();
            return;
        }

        // ----- בניית רשימת סיומות שמותרות -----
        HashSet<string> allowedExtensions = languageList.Contains("all", StringComparer.OrdinalIgnoreCase)
            ? ExtensionsMap.Values.SelectMany(x => x).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : languageList.Where(l => ExtensionsMap.ContainsKey(l))
                          .SelectMany(l => ExtensionsMap[l])
                          .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // ----- סינון קבצים לפי סיומת + לא לכלול את קובץ ה-rsp עצמו -----
        var filteredFiles = allFiles.Where(f =>
            allowedExtensions.Contains(Path.GetExtension(f)) &&
            !string.Equals(Path.GetFileName(f), "bundle.rsp", StringComparison.OrdinalIgnoreCase)
        );

        if (!filteredFiles.Any())
        {
            Console.WriteLine("No matching files found for the selected language(s).");
            return;
        }

        // ----- מיון הקבצים -----
        filteredFiles = sort.ToLower() == "type"
            ? filteredFiles.OrderBy(f => Path.GetExtension(f)).ThenBy(f => Path.GetFileName(f))
            : filteredFiles.OrderBy(f => Path.GetFileName(f));

        // ----- כתיבת הקובץ הארוז -----
        using var writer = new StreamWriter(outputPath);
        string author = authorParts != null ? string.Join(" ", authorParts) : null;

        if (!string.IsNullOrEmpty(author))
        {
            writer.WriteLine($"// Author: {author}");
            writer.WriteLine();
        }

        foreach (var file in filteredFiles)
        {
            writer.WriteLine($"// ===== Start of {Path.GetFileName(file)} =====");
            if (note)
            {
                string relativePath = Path.GetRelativePath(currentDirectory, file);
                writer.WriteLine($"// Code source: {Path.GetFileName(file)} ({relativePath})");
            }

            var content = File.ReadAllText(file);
            if (removeEmptyLines)
            {
                content = string.Join(Environment.NewLine,
                    content.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None)
                           .Where(line => !string.IsNullOrWhiteSpace(line))
                );
            }

            writer.WriteLine(content);
            writer.WriteLine($"// ===== End of {Path.GetFileName(file)} =====");
            writer.WriteLine();
        }

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"✅ Bundled {filteredFiles.Count()} files into: {outputPath}");
        Console.ResetColor();

    }
    catch (Exception ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"❌ Error: {ex.Message}");
        Console.ResetColor();
    }

}, languageOption, outputOption, noteOption, sortOption, removeEmptyLinesOption, authorOption);

// ----- פקודת create-rsp עם alias -----
var createRspCommand = new Command("create-rsp", "Create a ready-to-use response file for the bundle command");
createRspCommand.AddAlias("cr");

createRspCommand.SetHandler(() =>
{
    Console.WriteLine("=== Create .rsp file for bundle command ===");

    Console.Write("Enter languages (comma-separated, or 'all'): ");
    var languages = Console.ReadLine();

    Console.Write("Enter output file name (leave empty for default 'bundle.txt'): ");
    var outputFile = Console.ReadLine();

    Console.Write("Sort by 'name' or 'type'? (default is 'name'): ");
    var sort = Console.ReadLine();

    Console.Write("Include code source note? (y/n): ");
    var note = Console.ReadLine();

    Console.Write("Remove empty lines? (y/n): ");
    var removeEmpty = Console.ReadLine();

    Console.Write("Enter author name (leave empty for none): ");
    var author = Console.ReadLine();

    string rspPath = Path.Combine(Directory.GetCurrentDirectory(), "bundle.rsp");
    var commandBuilder = new StringBuilder();
    commandBuilder.Append("bundle");

    if (!string.IsNullOrWhiteSpace(languages))
        commandBuilder.Append($" --language {languages}");
    if (!string.IsNullOrWhiteSpace(outputFile))
        commandBuilder.Append($" --output \"{outputFile}\"");
    if (!string.IsNullOrWhiteSpace(sort))
        commandBuilder.Append($" --sort {sort}");
    if (note?.Trim().ToLower() == "y")
        commandBuilder.Append(" --note");
    if (removeEmpty?.Trim().ToLower() == "y")
        commandBuilder.Append(" --remove-empty-lines");
    if (!string.IsNullOrWhiteSpace(author))
        commandBuilder.Append($" --author \"{author}\"");

    File.WriteAllText(rspPath, commandBuilder.ToString());

    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine($"\n✅ Response file created successfully at:");
    Console.WriteLine(rspPath);
    Console.ResetColor();

    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.WriteLine("\n👉 To run your bundle command type:");
    Console.WriteLine($"fib @bundle.rsp");
    Console.ResetColor();
});

// ----- rootCommand -----
var rootCommand = new RootCommand("root command for File Bundler CLI");
rootCommand.AddCommand(bundleCommand);
rootCommand.AddCommand(createRspCommand);
rootCommand.InvokeAsync(args);
