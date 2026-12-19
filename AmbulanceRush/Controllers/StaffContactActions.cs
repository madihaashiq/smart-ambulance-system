using Microsoft.AspNetCore.Mvc;

namespace AmbulanceRush.Controllers;

public partial class StaffController
{
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult MarkContacted(int id)
    {
        var hospitalId = _beds.GetHospitalIdForStaff(UserId);
        if (hospitalId == null) return Forbid();

        var result = _beds.MarkContacted(id, hospitalId.Value);

        TempData[result.Ok ? "Message" : "Error"] = result.Message;
        return RedirectToAction(nameof(Details), new { id });
    }
}