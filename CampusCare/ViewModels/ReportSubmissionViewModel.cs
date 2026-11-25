using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CampusCare.ViewModels
{
    public class ReportSubmissionViewModel
    {
        [Required]
        public string StudentNumber { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required]
        public int CategoryId { get; set; }

        [Required]
        public string Description { get; set; } = string.Empty;

        [Required]
        public string Location { get; set; } = string.Empty;

        public IFormFile? Photo { get; set; }

        public List<SelectListItem> Categories { get; set; } = new();
    }
}
