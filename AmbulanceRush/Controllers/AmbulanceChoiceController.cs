using System.Security.Claims;
using AmbulanceRush.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace AmbulanceRush.Controllers;

// Owner: Arfa. When no ambulance is free the hospital asks the patient:
// "wait for an ambulance" (Wait) or "I will come on my own" (Own). This saves the patient's answer.
[Authorize(Roles = "Patient")]
public class AmbulanceChoiceController : Controller
{
    private readonly Db _db;
    public AmbulanceChoiceController(Db db) { _db = db; }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Set(int RequestId, string Choice)
    {
        if (Choice != "Wait" && Choice != "Own") return RedirectToAction("History", "Dispatch");
        int userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        // only MY request, only while it is accepted and the hospital is waiting for my answer
        int saved = Convert.ToInt32(_db.Scalar(
            @"UPDATE EmergencyRequests SET AmbulanceChoice = @c
              WHERE RequestId = @r AND UserId = @u AND Status = 'Accepted' AND AmbulanceChoice = 'Asked';
              SELECT @@ROWCOUNT;",
            new SqlParameter("@c", Choice), new SqlParameter("@r", RequestId), new SqlParameter("@u", userId)));

        TempData["Info"] = saved != 1 ? "This request does not need an answer any more."
            : Choice == "Wait" ? "Okay. The hospital will send an ambulance as soon as one is free."
            : "Okay. Please reach the hospital as soon as you can. Your bed is reserved.";
        return RedirectToAction("History", "Dispatch");
    }
}