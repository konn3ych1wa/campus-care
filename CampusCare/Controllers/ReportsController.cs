using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using CampusCare.Data;
using CampusCare.Models;
using CampusCare.Services;
using CampusCare.ViewModels;

namespace CampusCare.Controllers
{
    public class ReportsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IEmailService _emailService;
        private readonly ILogger<ReportsController> _logger;

        // Email verification settings
        private const string OtpSessionKey = "PendingOtp";
        private const string VerifiedEmailSessionKey = "VerifiedEmail";
        private const int CodeLifetimeMinutes = 10;
        private const int ResendCooldownSeconds = 60;
        private const int MaxAttempts = 5;

        // What we keep in the session while the user is verifying
        private record PendingOtp(string Email, string Code, DateTime ExpiresUtc, DateTime SentUtc, int Attempts);

        public ReportsController(
            ApplicationDbContext context,
            IEmailService emailService,
            ILogger<ReportsController> logger)
        {
            _context = context;
            _emailService = emailService;
            _logger = logger;
        }

        // ========================================
        // STEP 1: EMAIL VERIFICATION PAGE
        // ========================================

        [HttpGet]
        public IActionResult Verify()
        {
            return View();
        }

        // Called by JavaScript when "Send verification code" (or "Resend code") is clicked
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendCode(string? email)
        {
            email = (email ?? string.Empty).Trim();

            if (email.Length == 0 || !new EmailAddressAttribute().IsValid(email))
            {
                return BadRequest(new { field = "email", message = "Please enter a valid email address." });
            }

            // Stop people from spamming the send button
            var existing = GetPendingOtp();
            if (existing != null)
            {
                var secondsSinceSent = (DateTime.UtcNow - existing.SentUtc).TotalSeconds;
                if (secondsSinceSent < ResendCooldownSeconds)
                {
                    var wait = (int)Math.Ceiling(ResendCooldownSeconds - secondsSinceSent);
                    return BadRequest(new
                    {
                        field = "email",
                        message = $"Please wait {wait} seconds before requesting a new code.",
                        retryAfter = wait
                    });
                }
            }

            // Random 6-digit code, e.g. "048213"
            var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

            try
            {
                await _emailService.SendAsync(
                    email,
                    "Your CampusCare verification code",
                    $"Your CampusCare verification code is: {code}\n\n" +
                    $"This code expires in {CodeLifetimeMinutes} minutes. " +
                    "If you did not request this, you can ignore this email.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send verification code to {Email}", email);
                return StatusCode(500, new { field = "email", message = "We couldn't send the code right now. Please try again." });
            }

            SavePendingOtp(new PendingOtp(
                email,
                code,
                DateTime.UtcNow.AddMinutes(CodeLifetimeMinutes),
                DateTime.UtcNow,
                0));

            return Ok(new
            {
                message = $"We sent a 6-digit code to {email}.",
                cooldown = ResendCooldownSeconds
            });
        }

        // Called by JavaScript when "Start reporting" is clicked
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ConfirmCode(string? email, string? code)
        {
            email = (email ?? string.Empty).Trim();
            code = (code ?? string.Empty).Trim();

            var pending = GetPendingOtp();

            if (pending == null || !string.Equals(pending.Email, email, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { field = "code", message = "Please request a verification code first.", requestNew = true });
            }

            if (DateTime.UtcNow > pending.ExpiresUtc)
            {
                HttpContext.Session.Remove(OtpSessionKey);
                return BadRequest(new { field = "code", message = "This code has expired. Please request a new one.", requestNew = true });
            }

            if (pending.Attempts >= MaxAttempts)
            {
                HttpContext.Session.Remove(OtpSessionKey);
                return BadRequest(new { field = "code", message = "Too many incorrect attempts. Please request a new code.", requestNew = true });
            }

            if (code != pending.Code)
            {
                SavePendingOtp(pending with { Attempts = pending.Attempts + 1 });
                return BadRequest(new { field = "code", message = "Incorrect code. Please try again." });
            }

            // Success: forget the code, remember the verified email
            HttpContext.Session.Remove(OtpSessionKey);
            HttpContext.Session.SetString(VerifiedEmailSessionKey, pending.Email);

            return Ok(new { redirectUrl = Url.Action(nameof(Start)) });
        }

        // ========================================
        // STEP 2: REPORTING PAGE (placeholder for now)
        // ========================================

        [HttpGet]
        public IActionResult Start()
        {
            var email = HttpContext.Session.GetString(VerifiedEmailSessionKey);

            // Not verified yet? Send them back to the email page
            if (string.IsNullOrEmpty(email))
            {
                return RedirectToAction(nameof(Verify));
            }

            ViewBag.Email = email;
            return View();
        }

        // ========================================
        // SESSION HELPERS
        // ========================================

        private PendingOtp? GetPendingOtp()
        {
            var json = HttpContext.Session.GetString(OtpSessionKey);
            return string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<PendingOtp>(json);
        }

        private void SavePendingOtp(PendingOtp otp)
        {
            HttpContext.Session.SetString(OtpSessionKey, JsonSerializer.Serialize(otp));
        }

        // ========================================
        // EXISTING REPORT FORM
        // ========================================

        [HttpGet]
        public IActionResult Create()
        {
            var model = new ReportSubmissionViewModel();

            model.Categories = _context.ReportCategories
                .Where(c => c.IsActive)
                .Select(c => new SelectListItem
                {
                    Value = c.Id.ToString(),
                    Text = c.Name
                })
                .ToList();

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Create(ReportSubmissionViewModel model)
        {
            if (!ModelState.IsValid)
            {
                model.Categories = _context.ReportCategories
                    .Where(c => c.IsActive)
                    .Select(c => new SelectListItem
                    {
                        Value = c.Id.ToString(),
                        Text = c.Name
                    })
                    .ToList();

                return View(model);
            }

            var report = new Report
            {
                ReportNumber = "CC-" + Guid.NewGuid().ToString("N")[..8].ToUpper(),
                StudentNumber = model.StudentNumber,
                Email = model.Email,
                CategoryId = model.CategoryId,
                Description = model.Description,
                Location = model.Location,
                Status = "Submitted",
                DateSubmitted = DateTime.Now
            };

            _context.Reports.Add(report);
            _context.SaveChanges();

            return RedirectToAction("Success", new { id = report.ReportNumber });
        }

        public IActionResult Success(string id)
        {
            ViewBag.ReportNumber = id;
            return View();
        }
    }
}
