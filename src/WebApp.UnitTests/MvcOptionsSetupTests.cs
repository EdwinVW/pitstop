namespace Pitstop.WebApp.UnitTests;

[TestClass]
public class MvcOptionsSetupTests
{
    [TestMethod]
    public void Configure_Should_Enable_Antiforgery_Validation_For_All_Unsafe_Requests()
    {
        var options = new MvcOptions();

        Pitstop.WebApp.MvcOptionsSetup.Configure(options);

        Assert.IsTrue(options.Filters.OfType<AutoValidateAntiforgeryTokenAttribute>().Any());
    }
}
