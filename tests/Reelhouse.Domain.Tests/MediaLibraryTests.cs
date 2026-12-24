using Reelhouse.Domain.Libraries;
using Xunit;

namespace Reelhouse.Domain.Tests;

public sealed class MediaLibraryTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc);

    private static string FullPath => Path.Combine(Path.GetTempPath(), "Movies");

    [Fact]
    public void Create_ValidInput_TrimsNameAndKeepsRoot()
    {
        var id = Guid.NewGuid();

        var library = MediaLibrary.Create(id, "  Films  ", LibraryKind.Movies, FullPath, Now);

        Assert.Equal(id, library.Id);
        Assert.Equal("Films", library.Name);
        Assert.Equal(LibraryKind.Movies, library.Kind);
        Assert.Equal(FullPath, library.RootPath);
        Assert.Equal(Now, library.CreatedUtc);
    }

    [Fact]
    public void Create_EmptyId_Throws()
    {
        Assert.Throws<ArgumentException>(() => MediaLibrary.Create(Guid.Empty, "Films", LibraryKind.Movies, FullPath, Now));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankName_Throws(string name)
    {
        Assert.Throws<ArgumentException>(() => MediaLibrary.Create(Guid.NewGuid(), name, LibraryKind.Movies, FullPath, Now));
    }

    [Fact]
    public void Create_NameTooLong_Throws()
    {
        var name = new string('n', MediaLibrary.MaxNameLength + 1);

        Assert.Throws<ArgumentException>(() => MediaLibrary.Create(Guid.NewGuid(), name, LibraryKind.Movies, FullPath, Now));
    }

    [Fact]
    public void Create_RelativeRoot_Throws()
    {
        Assert.Throws<ArgumentException>(() => MediaLibrary.Create(Guid.NewGuid(), "Films", LibraryKind.Movies, @"Movies\Films", Now));
    }

    [Fact]
    public void Create_UndefinedKind_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MediaLibrary.Create(Guid.NewGuid(), "Films", (LibraryKind)99, FullPath, Now));
    }
}
