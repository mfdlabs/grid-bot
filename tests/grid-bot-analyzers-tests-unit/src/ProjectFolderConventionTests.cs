namespace Grid.Bot.Analyzers.Tests.Unit;

using System;
using System.IO;
using System.Xml.Linq;
using System.Diagnostics;
using System.Threading.Tasks;

using Xunit;

/// <summary>
/// Tests project folder naming conventions.
/// </summary>
public sealed class ProjectFolderConventionTests
{
    /// <summary>
    /// Checks both the project directory and its parent when the project is in src.
    /// </summary>
    /// <param name="folder">The project folder name.</param>
    /// <param name="useSrc">Whether the project is placed under src.</param>
    /// <param name="expectError">Whether an error is expected.</param>
    /// <returns>A task representing the test.</returns>
    [Theory]
    [InlineData("grid-client", false, false)]
    [InlineData("Grid.Client", false, true)]
    [InlineData("grid-client", true, false)]
    [InlineData("Grid.Client", true, true)]
    [InlineData("grid--client", false, true)]
    public async Task ProjectFolderNamesUseKebabCase(string folder, bool useSrc, bool expectError)
    {
        var temporaryRoot = Path.Combine(Path.GetTempPath(), $"grid-bot-folder-test-{Guid.NewGuid():N}");
        try
        {
            var projectDirectory = Path.Combine(temporaryRoot, folder);
            if (useSrc)
                projectDirectory = Path.Combine(projectDirectory, "src");
            Directory.CreateDirectory(projectDirectory);

            var targetPath = Path.Combine(temporaryRoot, "project-folder-conventions.targets");
            await using (var stream = typeof(ProjectFolderConventionTests).Assembly
                .GetManifestResourceStream("ProjectFolderConventionsTarget"))
            {
                Assert.NotNull(stream);
                await using var target = File.Create(targetPath);
                await stream.CopyToAsync(target);
            }

            var projectPath = Path.Combine(projectDirectory, "Fixture.csproj");
            new XDocument(new XElement("Project",
                new XElement("Import", new XAttribute("Project", targetPath)))).Save(projectPath);

            var startInfo = new ProcessStartInfo("dotnet")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            foreach (var argument in new[] { "msbuild", projectPath, "-nologo", "-t:CheckProjectFolderConventions", "-v:quiet" })
                startInfo.ArgumentList.Add(argument);

            using var process = Process.Start(startInfo);
            Assert.NotNull(process);
            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var output = await outputTask + await errorTask;

            Assert.True(expectError ? process.ExitCode != 0 : process.ExitCode == 0, output);
            Assert.Equal(expectError, output.Contains("error GRID003", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            if (Directory.Exists(temporaryRoot))
                Directory.Delete(temporaryRoot, recursive: true);
        }
    }
}
