using System.ComponentModel.DataAnnotations;

namespace merge.Models
{
    public class LoginViewModel
    {
        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress]
        [Display(Name = "User Email Address")]
        public string U_email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Password is required.")]
        [DataType(DataType.Password)]
        [Display(Name = "User Password")]
        public string U_Password { get; set; } = string.Empty;
    }

    public class RegisterOtpViewModel
    {
        [Required(ErrorMessage = "Name is required.")]
        [Display(Name = "Your Name")]
        public string U_Name { get; set; } = string.Empty;

        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress]
        [Display(Name = "Your Email Address")]
        public string U_email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Password is required.")]
        [DataType(DataType.Password)]
        [Display(Name = "Your Password")]
        public string U_Password { get; set; } = string.Empty;

        [Required(ErrorMessage = "OTP is required.")]
        [StringLength(4, MinimumLength = 4, ErrorMessage = "OTP must be 4 digits.")]
        [Display(Name = "Enter 4-Digit OTP")]
        public string OtpInput { get; set; } = string.Empty;
    }
}