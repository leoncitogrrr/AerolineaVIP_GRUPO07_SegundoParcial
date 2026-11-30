#nullable disable

using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using MoldeMVC_Core.Models;

namespace MoldeMVC_Core.Areas.Identity.Pages.Account
{
    public class RegisterModel : PageModel
    {
        private readonly SignInManager<IdentityUser> _signInManager;
        private readonly UserManager<IdentityUser> _userManager;
        private readonly ILogger<RegisterModel> _logger;

        public RegisterModel(
            UserManager<IdentityUser> userManager,
            SignInManager<IdentityUser> signInManager,
            ILogger<RegisterModel> logger)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _logger = logger;
        }

        [BindProperty]
        public InputModel Input { get; set; }

        public string ReturnUrl { get; set; }

        public IList<AuthenticationScheme> ExternalLogins { get; set; }

        // Roles que se muestran en la lista desplegable (solo los permitidos al público)
        public string[] RolesDisponibles => RolesSistema.RegistroPublico;

        public class InputModel
        {
            [Required(ErrorMessage = "El usuario es obligatorio.")]
            [StringLength(30, MinimumLength = 3, ErrorMessage = "El usuario debe tener entre 3 y 30 caracteres.")]
            [Display(Name = "Usuario")]
            public string UserName { get; set; }

            [Required(ErrorMessage = "El correo es obligatorio.")]
            [EmailAddress(ErrorMessage = "Ingrese un correo válido.")]
            [Display(Name = "Correo electrónico")]
            public string Email { get; set; }

            [Required(ErrorMessage = "La contraseña es obligatoria.")]
            [StringLength(100, MinimumLength = 6, ErrorMessage = "La contraseña debe tener al menos {2} caracteres.")]
            [DataType(DataType.Password)]
            [Display(Name = "Contraseña")]
            public string Password { get; set; }

            [DataType(DataType.Password)]
            [Display(Name = "Confirmar contraseña")]
            [Compare("Password", ErrorMessage = "La contraseña y su confirmación no coinciden.")]
            public string ConfirmPassword { get; set; }

            [Required(ErrorMessage = "Seleccione un rol.")]
            [Display(Name = "Rol")]
            public string Rol { get; set; }
        }

        public async Task OnGetAsync(string returnUrl = null)
        {
            ReturnUrl = returnUrl;
            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();
        }

        public async Task<IActionResult> OnPostAsync(string returnUrl = null)
        {
            returnUrl ??= Url.Content("~/");
            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();

            // VALIDACIÓN EN EL SERVIDOR: aunque alguien manipule el formulario, solo se acepta un rol público.
            if (Input != null && !RolesSistema.RegistroPublico.Contains(Input.Rol))
            {
                ModelState.AddModelError("Input.Rol", "El rol seleccionado no está permitido en el registro público.");
            }

            if (!ModelState.IsValid)
            {
                return Page();
            }

            try
            {
                var user = new IdentityUser
                {
                    UserName = Input.UserName,
                    Email = Input.Email,
                    EmailConfirmed = true
                };

                var result = await _userManager.CreateAsync(user, Input.Password);
                if (!result.Succeeded)
                {
                    foreach (var error in result.Errors)
                    {
                        ModelState.AddModelError(string.Empty, error.Description);
                    }
                    return Page();
                }

                // Asigna el rol; si falla, se elimina el usuario para no dejarlo sin rol
                var rolResult = await _userManager.AddToRoleAsync(user, Input.Rol);
                if (!rolResult.Succeeded)
                {
                    await _userManager.DeleteAsync(user);
                    ModelState.AddModelError(string.Empty, "No se pudo asignar el rol. Intente nuevamente.");
                    return Page();
                }

                _logger.LogInformation("Usuario {Usuario} registrado con el rol {Rol}.", user.UserName, Input.Rol);

                await _signInManager.SignInAsync(user, isPersistent: false);
                return LocalRedirect(returnUrl);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al registrar el usuario {Usuario}.", Input?.UserName);
                ModelState.AddModelError(string.Empty, "Ocurrió un error al crear la cuenta. Intente nuevamente.");
                return Page();
            }
        }
    }
}