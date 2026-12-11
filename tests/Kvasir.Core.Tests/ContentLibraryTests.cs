using Kvasir.Core.Knowledge;
using Shouldly;

namespace Kvasir.Core.Tests;

public sealed class ContentLibraryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kvasir-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private ContentLibrary Library()
    {
        Directory.CreateDirectory(Path.Combine(_root, "prompts"));
        File.WriteAllText(Path.Combine(_root, "prompts", "core-rules.md"), "# Core rules");
        return new ContentLibrary(_root);
    }

    [Fact]
    public void A_file_is_read_relative_to_the_content_folder()
    {
        var library = Library();

        library.Read("prompts/core-rules.md").ShouldBe("# Core rules");
        library.Exists("prompts/core-rules.md").ShouldBeTrue();
        library.Read("prompts/missing.md").ShouldBeEmpty();
        library.Exists("prompts/missing.md").ShouldBeFalse();
    }

    [Fact]
    public void The_library_holds_no_notes_of_its_own()
    {
        // Reference notes are the user's own and come from their context sources. Nothing next to
        // the app may stand in for them.
        Directory.Exists(Path.Combine(AppContext.BaseDirectory, "context")).ShouldBeFalse();
        typeof(ContentLibrary).GetProperties().Select(p => p.Name).ShouldBe(["Root"]);
    }

    [Fact]
    public void A_folder_without_the_prompt_files_is_refused()
    {
        Directory.CreateDirectory(_root);

        Should.Throw<DirectoryNotFoundException>(() => new ContentLibrary(_root));
    }

    [Fact]
    public void A_path_outside_the_content_folder_is_refused()
    {
        var library = Library();

        Should.Throw<ArgumentException>(() => library.Read("../../outside.txt"));
    }

    [Fact]
    public void A_sibling_folder_whose_name_starts_like_the_content_folder_is_outside_too()
    {
        var library = Library();
        var sibling = _root + "-private";
        Directory.CreateDirectory(sibling);
        try
        {
            File.WriteAllText(Path.Combine(sibling, "secret.txt"), "not Kvasir's to read");

            Should.Throw<ArgumentException>(() => library.Read($"../{Path.GetFileName(sibling)}/secret.txt"));
        }
        finally
        {
            Directory.Delete(sibling, recursive: true);
        }
    }
}
