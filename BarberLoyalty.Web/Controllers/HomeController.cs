using BarberLoyalty.Web.Models;
using BarberLoyalty.Web.Services;
using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;
using System.Security.Cryptography;

namespace BarberLoyalty.Web.Controllers
{
    public class HomeController : Controller
    {
        // No characters that look alike (0/O, 1/I), so the text is easy to compare by eye.
        private const string TestCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        // Phase 1: the scan test page.
        public IActionResult Index()
        {
            return View();
        }

        // Phase 1: a random text to check the scanner with. It is not a visit token.
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult TestQr()
        {
            var text = "BARBERLOYALTY-TEST-" + RandomNumberGenerator.GetString(TestCodeAlphabet, 6);
            return View(new TestQrViewModel(text, QrCodeSvg.Render(text)));
        }

        public IActionResult Privacy()
        {
            return View();
        }

        // Also shows when a form post failed, whatever came with that post.
        [IgnoreAntiforgeryToken]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
