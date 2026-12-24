using Reelhouse.Domain.Settings;
using Xunit;

namespace Reelhouse.Domain.Tests;

public sealed class AppSettingTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Create_ValidKeyAndValue_SetsPropertiesAndUtcTimestamp()
    {
        var setting = AppSetting.Create("server.name", "Living room", Now);

        Assert.Equal("server.name", setting.Key);
        Assert.Equal("Living room", setting.Value);
        Assert.Equal(Now, setting.UpdatedUtc);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankKey_Throws(string key)
    {
        Assert.Throws<ArgumentException>(() => AppSetting.Create(key, "value", Now));
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("tab\tkey")]
    public void Create_KeyWithWhitespace_Throws(string key)
    {
        Assert.Throws<ArgumentException>(() => AppSetting.Create(key, "value", Now));
    }

    [Fact]
    public void Create_KeyTooLong_Throws()
    {
        var key = new string('k', AppSetting.MaxKeyLength + 1);

        Assert.Throws<ArgumentException>(() => AppSetting.Create(key, "value", Now));
    }

    [Fact]
    public void Create_ValueTooLong_Throws()
    {
        var value = new string('v', AppSetting.MaxValueLength + 1);

        Assert.Throws<ArgumentException>(() => AppSetting.Create("key", value, Now));
    }

    [Fact]
    public void Create_NullValue_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => AppSetting.Create("key", null!, Now));
    }

    [Fact]
    public void Create_LocalTimestamp_Throws()
    {
        var local = new DateTime(2026, 12, 24, 10, 0, 0, DateTimeKind.Local);

        Assert.Throws<ArgumentException>(() => AppSetting.Create("key", "value", local));
    }

    [Fact]
    public void Update_ChangesValueAndTimestamp()
    {
        var setting = AppSetting.Create("key", "old", Now);
        var later = Now.AddMinutes(5);

        setting.Update("new", later);

        Assert.Equal("new", setting.Value);
        Assert.Equal(later, setting.UpdatedUtc);
    }
}
