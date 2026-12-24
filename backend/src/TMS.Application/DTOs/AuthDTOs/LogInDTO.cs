using System.ComponentModel.DataAnnotations;

namespace TMS.Application.DTOs.AuthDTOs
{
    public class LogInDTO
    {
        [Required, StringLength(50)]
        public string Username { get; set; } = string.Empty;
        [Required]
        public string Password { get; set; } = string.Empty;
    }
}
