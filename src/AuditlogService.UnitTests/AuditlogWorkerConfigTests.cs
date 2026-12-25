namespace Pitstop.AuditlogService.UnitTests;

[TestClass]
public class AuditlogWorkerConfigTests
{
    [TestMethod]
    public void CreateFrom_Should_Resolve_Relative_Path_Against_Temp_Folder()
    {
        // act
        var config = AuditlogWorkerConfig.CreateFrom("pitstop/auditlog");

        // assert
        string expected = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "pitstop", "auditlog"));
        Assert.AreEqual(expected, config.LogPath);
    }

    [TestMethod]
    public void CreateFrom_Should_Use_Absolute_Path_As_Is()
    {
        // arrange
        string absolutePath = Path.Combine(Path.GetTempPath(), "some", "auditlog");

        // act
        var config = AuditlogWorkerConfig.CreateFrom(absolutePath);

        // assert
        Assert.AreEqual(Path.GetFullPath(absolutePath), config.LogPath);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public void CreateFrom_Should_Throw_When_Path_Is_Missing(string configuredPath)
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => AuditlogWorkerConfig.CreateFrom(configuredPath));
    }
}
