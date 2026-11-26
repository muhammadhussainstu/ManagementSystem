using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace merge.Models
{
    [Table("APPLICANT")]
    public class Applicant
    {
        [Key]
        public int AP_ID { get; set; }

        [Required(ErrorMessage = "Name is required.")]
        [StringLength(100)]
        [Display(Name = "Your Name")]
        public string AP_NAME { get; set; } = string.Empty;

        [Required(ErrorMessage = "Age is required.")]
        [Range(1, 130, ErrorMessage = "Enter a valid age.")]
        [Display(Name = "Age")]
        public int AP_AGE { get; set; }

        [Required(ErrorMessage = "Service/Reason for visit is required.")]
        [StringLength(250)]
        [Display(Name = "Service / Reason for Visit")]
        public string AP_PURPOSE { get; set; } = string.Empty;

        [Required(ErrorMessage = "Preferred date is required.")]
        [DataType(DataType.Date)]
        [Display(Name = "Preferred Date")]
        public DateOnly AP_DATE { get; set; }

        [Required(ErrorMessage = "Doctor name is required.")]
        [StringLength(100)]
        [Display(Name = "Doctor Name")]
        public string AP_DOC { get; set; } = string.Empty;

        [Required(ErrorMessage = "Phone number is required.")]
        [Display(Name = "Phone Number")]
        public long AP_PHONE { get; set; }

        [Required(ErrorMessage = "Preferred time is required.")]
        [DataType(DataType.Time)]
        [Display(Name = "Preferred Time")]
        public TimeOnly AP_TIME { get; set; }

        [Required(ErrorMessage = "Appointment type is required.")]
        [StringLength(50)]
        [Display(Name = "Type (In-Person / Online)")]
        public string AP_TYPE { get; set; } = string.Empty;

        [Required(ErrorMessage = "Notes/Details are required.")]
        [StringLength(500)]
        [Display(Name = "Notes / Additional Details")]
        public string AP_DETAIL { get; set; } = string.Empty;

        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        [StringLength(150)]
        [Display(Name = "Email")]
        public string U_email { get; set; } = string.Empty;
    }
}