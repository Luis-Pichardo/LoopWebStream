using LoopWebStream.Models;
using LoopWebStream.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;

namespace LoopWebStream.Controllers
{
    [Authorize]
    public class HomeController : Controller
    {
        private readonly PlatformStatusService _status;
        private readonly StreamStateService _streamState;

        public HomeController(PlatformStatusService status, StreamStateService streamState)
        {
            _status = status;
            _streamState = streamState;
        }

        public IActionResult Index()
        {
            var platforms = _status.GetAll();
            var current = _streamState.Load();
            ViewBag.CurrentStream = current;
            return View(platforms);
        }

        [HttpPost]
        public IActionResult Disconnect(string name)
        {
            _status.SetConnected(name, false);
            _status.SetStreaming(name, false);
            _streamState.Clear();
            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult StopStream(string name)
        {
            _status.SetStreaming(name, false);
            _streamState.Clear();
            return RedirectToAction("Index");
        }
    }
}
