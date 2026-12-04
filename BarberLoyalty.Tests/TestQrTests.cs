using BarberLoyalty.Web.Controllers;
using BarberLoyalty.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace BarberLoyalty.Tests;

public class TestQrTests
{
    private static TestQrViewModel OpenTestQrPage()
    {
        var view = Assert.IsType<ViewResult>(new HomeController().TestQr());
        return Assert.IsType<TestQrViewModel>(view.Model);
    }

    [Fact]
    public void Shows_a_QR_code_for_a_plain_text_not_a_url()
    {
        var model = OpenTestQrPage();

        Assert.Matches("^BARBERLOYALTY-TEST-[A-HJ-NP-Z2-9]{6}$", model.Text);
        Assert.StartsWith("<svg", model.Svg);
    }

    [Fact]
    public void Makes_a_new_text_every_time()
    {
        Assert.NotEqual(OpenTestQrPage().Text, OpenTestQrPage().Text);
    }
}
