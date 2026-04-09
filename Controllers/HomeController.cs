using LoopWebStream.Models;
using LoopWebStream.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace LoopWebStream.Controllers
{
    [Authorize]
    public class HomeController : Controller
    {
        private readonly SessionStoreService _sessionStore;
        private readonly MultiStreamService _multiStream;
        private readonly YouTubeAuthService _ytAuth;

        public HomeController(
            SessionStoreService sessionStore,
            MultiStreamService multiStream,
            YouTubeAuthService ytAuth)
        {
            _sessionStore = sessionStore;
            _multiStream  = multiStream;
            _ytAuth       = ytAuth;
        }

        private string UserId => User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? User.Identity?.Name ?? "default";

        public IActionResult Index()
        {
            var sessions = _sessionStore.GetUserSessions(UserId)
                .Where(s => s.IsStreaming || s.IsPending)
                .OrderByDescending(s => s.ActualStartTime ?? s.ScheduledStartTime ?? s.CreatedAt)
                .ToList();

            ViewBag.IsYouTubeConnected = _ytAuth.IsConnected(UserId);
            return View(sessions);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult StopStream(string sessionId)
        {
            _multiStream.Stop(sessionId);

            var session = _sessionStore.GetSession(UserId, sessionId);
            if (session != null)
            {
                session.IsStreaming = false;
                session.HasEnded    = true;
                _sessionStore.UpsertSession(session);
            }

            return RedirectToAction("Index");
        }

        [HttpGet]
        public IActionResult Error()
        {
            return View(new ErrorViewModel
            {
                RequestId = System.Diagnostics.Activity.Current?.Id
                    ?? HttpContext.TraceIdentifier
            });
        }
    }
}
