using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using CampusCare.Data;
using CampusCare.Models;
using CampusCare.ViewModels;

namespace CampusCare.Controllers
{
    public class ReportsController : Controller
    {
        private readonly ApplicationDbContext _context;

        public ReportsController(ApplicationDbContext context)
        {
            _context = context;
        }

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
