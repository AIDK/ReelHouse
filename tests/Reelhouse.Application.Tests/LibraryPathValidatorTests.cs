using Reelhouse.Application.Libraries;
using Xunit;

namespace Reelhouse.Application.Tests;

public sealed class LibraryPathValidatorTests
{
    private static readonly string Base = Path.Combine(Path.GetTempPath(), "reelhouse-validator");
    private static readonly string MoviesFolder = Path.Combine(Base, "Movies");
    private static readonly string DataFolder = Path.Combine(Base, "Data");

    private static FakePathInspector CreateInspector()
    {
        var inspector = new FakePathInspector();
        inspector.Directories.Add(PathRules.Normalize(Base));
        inspector.Directories.Add(PathRules.Normalize(MoviesFolder));
        inspector.Directories.Add(PathRules.Normalize(DataFolder));
        return inspector;
    }

    [Fact]
    public void ValidRoot_ReturnsNormalisedPath()
    {
        var validator = new LibraryPathValidator(CreateInspector());

        var result = validator.ValidateNewRoot(MoviesFolder + Path.DirectorySeparatorChar, Array.Empty<string>(), DataFolder);

        Assert.True(result.IsValid);
        Assert.Equal(PathRules.Normalize(MoviesFolder), result.NormalizedPath);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankPath_Fails(string path)
    {
        var result = new LibraryPathValidator(CreateInspector()).ValidateNewRoot(path, Array.Empty<string>(), DataFolder);

        Assert.False(result.IsValid);
    }

    [Fact]
    public void RelativePath_Fails()
    {
        var result = new LibraryPathValidator(CreateInspector()).ValidateNewRoot(@"Movies\Films", Array.Empty<string>(), DataFolder);

        Assert.False(result.IsValid);
        Assert.Contains("full path", result.Errors[0]);
    }

    [Fact]
    public void NetworkPath_Fails()
    {
        var result = new LibraryPathValidator(CreateInspector()).ValidateNewRoot(@"\\NAS\Movies", Array.Empty<string>(), DataFolder);

        Assert.False(result.IsValid);
        Assert.Contains("Network paths", result.Errors[0]);
    }

    [Fact]
    public void DriveRoot_Fails()
    {
        var driveRoot = Path.GetPathRoot(Path.GetTempPath())!;

        var result = new LibraryPathValidator(CreateInspector()).ValidateNewRoot(driveRoot, Array.Empty<string>(), DataFolder);

        Assert.False(result.IsValid);
        Assert.Contains("not a whole drive", result.Errors[0]);
    }

    [Fact]
    public void MissingFolder_Fails()
    {
        var missing = Path.Combine(Base, "Missing");

        var result = new LibraryPathValidator(CreateInspector()).ValidateNewRoot(missing, Array.Empty<string>(), DataFolder);

        Assert.False(result.IsValid);
        Assert.Contains("does not exist", result.Errors[0]);
    }

    [Fact]
    public void ReparsePointRoot_Fails()
    {
        var inspector = CreateInspector();
        inspector.Reparse.Add(PathRules.Normalize(MoviesFolder));

        var result = new LibraryPathValidator(inspector).ValidateNewRoot(MoviesFolder, Array.Empty<string>(), DataFolder);

        Assert.False(result.IsValid);
        Assert.Contains("junctions", result.Errors[0]);
    }

    [Fact]
    public void UnreadableFolder_Fails()
    {
        var inspector = CreateInspector();
        inspector.Unreadable.Add(PathRules.Normalize(MoviesFolder));

        var result = new LibraryPathValidator(inspector).ValidateNewRoot(MoviesFolder, Array.Empty<string>(), DataFolder);

        Assert.False(result.IsValid);
        Assert.Contains("cannot read", result.Errors[0]);
    }

    [Fact]
    public void FolderInsideDataFolder_Fails()
    {
        var inspector = CreateInspector();
        var inside = Path.Combine(DataFolder, "Films");
        inspector.Directories.Add(PathRules.Normalize(inside));

        var result = new LibraryPathValidator(inspector).ValidateNewRoot(inside, Array.Empty<string>(), DataFolder);

        Assert.False(result.IsValid);
        Assert.Contains("data folder", result.Errors[0]);
    }

    [Fact]
    public void DataFolderInsideLibrary_Fails()
    {
        var result = new LibraryPathValidator(CreateInspector()).ValidateNewRoot(Base, Array.Empty<string>(), DataFolder);

        Assert.False(result.IsValid);
        Assert.Contains("data folder", result.Errors[0]);
    }

    [Fact]
    public void OverlappingExistingLibrary_Fails()
    {
        var inspector = CreateInspector();
        var child = Path.Combine(MoviesFolder, "Kids");
        inspector.Directories.Add(PathRules.Normalize(child));
        var existing = new[] { PathRules.Normalize(MoviesFolder) };

        var result = new LibraryPathValidator(inspector).ValidateNewRoot(child, existing, DataFolder);

        Assert.False(result.IsValid);
        Assert.Contains("overlaps", result.Errors[0]);
    }

    [Fact]
    public void ParentOfExistingLibrary_Fails()
    {
        var existing = new[] { PathRules.Normalize(MoviesFolder) };

        var result = new LibraryPathValidator(CreateInspector()).ValidateNewRoot(Base, existing, Path.Combine(Path.GetTempPath(), "other-data"));

        Assert.False(result.IsValid);
        Assert.Contains("overlaps", result.Errors[0]);
    }

    [Fact]
    public void TraversalThatLandsOutsideRoots_IsNormalisedBeforeChecks()
    {
        var inspector = CreateInspector();
        var traversal = Path.Combine(MoviesFolder, "..", "..", "reelhouse-validator-tv");
        var resolved = PathRules.Normalize(traversal);
        inspector.Directories.Add(resolved);

        var result = new LibraryPathValidator(inspector).ValidateNewRoot(traversal, Array.Empty<string>(), DataFolder);

        Assert.True(result.IsValid);
        Assert.Equal(resolved, result.NormalizedPath);
    }
}

internal sealed class FakePathInspector : IPathInspector
{
    public HashSet<string> Directories { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> Reparse { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> Unreadable { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool DirectoryExists(string path) => Directories.Contains(path);

    public bool IsReparsePoint(string path) => Reparse.Contains(path);

    public bool IsReadable(string path) => !Unreadable.Contains(path);
}
