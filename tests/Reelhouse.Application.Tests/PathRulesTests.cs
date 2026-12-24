using Reelhouse.Application.Libraries;
using Xunit;

namespace Reelhouse.Application.Tests;

public sealed class PathRulesTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "reelhouse-root");

    [Fact]
    public void IsSameOrInside_ChildPath_IsTrue()
    {
        Assert.True(PathRules.IsSameOrInside(Path.Combine(Root, "Films"), Root));
    }

    [Fact]
    public void IsSameOrInside_SameFolder_IsTrue()
    {
        Assert.True(PathRules.IsSameOrInside(Root, Root));
    }

    [Fact]
    public void IsSameOrInside_SiblingWithSharedPrefix_IsFalse()
    {
        // "reelhouse-root-other" starts with the root's text but is a different folder.
        Assert.False(PathRules.IsSameOrInside(Root + "-other", Root));
    }

    [Fact]
    public void IsWithinRoot_TraversalOutOfRoot_IsFalse()
    {
        var traversal = Path.Combine(Root, "..", "secret");

        Assert.False(PathRules.IsWithinRoot(Root, traversal));
    }

    [Fact]
    public void IsWithinRoot_TraversalThatStaysInRoot_IsTrue()
    {
        var inside = Path.Combine(Root, "Films", "..", "TV");

        Assert.True(PathRules.IsWithinRoot(Root, inside));
    }

    [Fact]
    public void IsWithinRoot_RelativeCandidate_IsFalse()
    {
        Assert.False(PathRules.IsWithinRoot(Root, @"Films\movie.mkv"));
    }

    [Theory]
    [InlineData(@"\\server\share\Movies")]
    [InlineData("//server/share/Movies")]
    public void IsUncPath_NetworkPaths_AreDetected(string path)
    {
        Assert.True(PathRules.IsUncPath(path));
    }

    [Fact]
    public void IsUncPath_LocalPath_IsNotDetected()
    {
        Assert.False(PathRules.IsUncPath(Path.Combine(Root, "Films")));
    }

    [Fact]
    public void IsDriveRoot_RootOfDrive_IsTrue()
    {
        var driveRoot = Path.GetPathRoot(Path.GetTempPath())!;

        Assert.True(PathRules.IsDriveRoot(PathRules.Normalize(driveRoot)));
    }

    [Fact]
    public void IsDriveRoot_Folder_IsFalse()
    {
        Assert.False(PathRules.IsDriveRoot(PathRules.Normalize(Root)));
    }
}
