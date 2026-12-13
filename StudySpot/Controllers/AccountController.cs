using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using StudySpot.Data.Entities;
using StudySpot.Services;
using StudySpot.ViewModels.Account;

namespace StudySpot.Controllers;

public class AccountController : Controller
{
    // One message for every failure, so it does not reveal whether an account exists or is locked.
    private const string LoginFailedMessage =
        "Sign-in failed. Check your email and password. After several failed attempts, an account is locked for 15 minutes.";

    private readonly IAccountService accountService;
    private readonly SignInManager<ApplicationUser> signInManager;

    public AccountController(IAccountService accountService, SignInManager<ApplicationUser> signInManager)
    {
        this.accountService = accountService;
        this.signInManager = signInManager;
    }

    [HttpGet]
    public IActionResult Register()
    {
        if (IsSignedIn)
        {
            return RedirectToHome();
        }

        return View(new RegisterViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (IsSignedIn)
        {
            return RedirectToHome();
        }

        if (ModelState.IsValid)
        {
            var user = new ApplicationUser { UserName = model.Email, Email = model.Email };
            var result = await accountService.RegisterAsync(user, model.Password);

            if (result.Succeeded)
            {
                await signInManager.SignInAsync(user, isPersistent: false);
                TempData["SuccessMessage"] = "Your account was created.";

                return RedirectToHome();
            }

            AddRegistrationError(result);
        }

        return View(model);
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl)
    {
        if (IsSignedIn)
        {
            return RedirectToHome();
        }

        ViewData["ReturnUrl"] = returnUrl;

        return View(new LoginViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl)
    {
        if (IsSignedIn)
        {
            return RedirectToHome();
        }

        if (ModelState.IsValid)
        {
            var result = await signInManager.PasswordSignInAsync(
                model.Email, model.Password, model.RememberMe, lockoutOnFailure: true);

            if (result.Succeeded)
            {
                return RedirectToLocal(returnUrl);
            }

            ModelState.AddModelError(string.Empty, LoginFailedMessage);
        }

        ViewData["ReturnUrl"] = returnUrl;

        return View(model);
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();

        return RedirectToHome();
    }

    [HttpGet]
    public IActionResult AccessDenied()
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;

        return View();
    }

    private bool IsSignedIn => User.Identity?.IsAuthenticated == true;

    private RedirectToActionResult RedirectToHome() => RedirectToAction("Index", "Home");

    // Account pages are skipped: an expired Logout request would otherwise return to an address without a page.
    private IActionResult RedirectToLocal(string? returnUrl)
    {
        if (Url.IsLocalUrl(returnUrl) && !returnUrl.StartsWith("/Account/", StringComparison.OrdinalIgnoreCase))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToHome();
    }

    private void AddRegistrationError(IdentityResult result)
    {
        var codes = result.Errors.Select(e => e.Code).ToList();

        if (codes.Contains(nameof(IdentityErrorDescriber.DuplicateUserName))
            || codes.Contains(nameof(IdentityErrorDescriber.DuplicateEmail)))
        {
            ModelState.AddModelError(nameof(RegisterViewModel.Email), "An account with this email address already exists.");
        }
        else if (codes.Contains(nameof(IdentityErrorDescriber.InvalidUserName))
            || codes.Contains(nameof(IdentityErrorDescriber.InvalidEmail)))
        {
            ModelState.AddModelError(nameof(RegisterViewModel.Email), "This email address cannot be used.");
        }
        else
        {
            ModelState.AddModelError(string.Empty, "Your account could not be created. Please try again.");
        }
    }
}
