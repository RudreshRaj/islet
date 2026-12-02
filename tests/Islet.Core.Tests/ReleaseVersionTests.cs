using Islet.Core.Updates;

namespace Islet.Core.Tests;

public class ReleaseVersionTests
{
    [Theory]
    [InlineData("v0.3.0", "0.2.0.0", true)]
    [InlineData("v0.2.0", "0.2.0.0", false)]
    [InlineData("0.2.1", "0.2.0", true)]
    [InlineData("v0.1.9", "0.2.0", false)]
    [InlineData("v1.0.0-beta", "0.9.0", true)]
    [InlineData("nightly", "0.1.0", false)]
    [InlineData(null, "0.1.0", false)]
    public void ComparesTagsWithTheRunningVersion(string? tag, string current, bool newer) =>
        Assert.Equal(newer, ReleaseVersion.IsNewer(tag, Version.Parse(current)));
}
