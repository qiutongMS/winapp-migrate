using UwpMigration.Contracts;

namespace UwpMigration.Mechanical.Tests;

[TestClass]
public sealed class MigrationContractVersionsTests
{
    [TestMethod]
    public void MechanicalReportVersionMatchesQualifiedSchema()
    {
        Assert.AreEqual("2.0", MigrationContractVersions.MechanicalReport);
        Assert.AreEqual(
            MigrationContractVersions.MechanicalReport,
            MigrationReport.CurrentSchemaVersion);
    }
}
