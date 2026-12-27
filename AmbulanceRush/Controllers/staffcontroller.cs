using System.Security.Claims;
using AmbulanceRush.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AmbulanceRush.Controllers;

[Authorize(Roles = "HospitalStaff")]
public partial class StaffController : Controller
{
    private readonly BedService _beds;

    public StaffController(BedService beds)
    {
        _beds = beds;
    }

    // The logged-in staff member's user id (stored by the login code)
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public IActionResult Dashboard()
    {
        var hospitalId = _beds.GetHospitalIdForStaff(UserId);
        if (hospitalId == null)
            return Content("Your account is not linked to a hospital.");

        ViewBag.Beds = _beds.GetBeds(hospitalId.Value);
        return View(_beds.GetRequests(hospitalId.Value));
    }

    public IActionResult Details(int id)
    {
        var hospitalId = _beds.GetHospitalIdForStaff(UserId);
        if (hospitalId == null)
            return Content("Your account is not linked to a hospital.");

        var request = _beds.GetRequest(id, hospitalId.Value);
        if (request == null)
            return NotFound();

        return View(request);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Accept(int id, string? bedType)
    {
        var hospitalId = _beds.GetHospitalIdForStaff(UserId);
        if (hospitalId == null) return Forbid();

        var result = _beds.Accept(id, UserId, hospitalId.Value,
            string.IsNullOrEmpty(bedType) ? null : bedType);

        TempData[result.Ok ? "Message" : "Error"] = result.Message;
        return RedirectToAction(nameof(Dashboard));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Reject(int id)
    {
        var hospitalId = _beds.GetHospitalIdForStaff(UserId);
        if (hospitalId == null) return Forbid();

        var result = _beds.Reject(id, UserId, hospitalId.Value);

        TempData[result.Ok ? "Message" : "Error"] = result.Message;
        return RedirectToAction(nameof(Dashboard));
    }

    // ---- Update beds ----

    public IActionResult Beds()
    {
        var hospitalId = _beds.GetHospitalIdForStaff(UserId);
        if (hospitalId == null)
            return Content("Your account is not linked to a hospital.");

        return View(_beds.GetBeds(hospitalId.Value));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult AddBed(string? bedNumber, string? bedType)
    {
        var hospitalId = _beds.GetHospitalIdForStaff(UserId);
        if (hospitalId == null) return Forbid();

        var result = _beds.AddBed(hospitalId.Value, bedNumber, bedType);

        TempData[result.Ok ? "Message" : "Error"] = result.Message;
        return RedirectToAction(nameof(Beds));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult DeleteBed(int id)
    {
        var hospitalId = _beds.GetHospitalIdForStaff(UserId);
        if (hospitalId == null) return Forbid();

        var result = _beds.DeleteBed(hospitalId.Value, id);

        TempData[result.Ok ? "Message" : "Error"] = result.Message;
        return RedirectToAction(nameof(Beds));
    }
}