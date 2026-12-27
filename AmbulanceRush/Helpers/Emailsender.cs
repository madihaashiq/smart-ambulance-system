using System.Net;
using System.Net.Mail;
using System.Text;

namespace AmbulanceRush.Helpers;

public static class EmailSender
{
    private const string Footer =
        "\n\n- Ambulance Rush (university demo project)\nIn a real emergency please call 1122.";

    // Sends ONE mail and waits for the result (used for the OTP, where we must know if it worked).
    public static bool Send(IConfiguration config, string to, string subject, string body)
    {
        var from = config["Email:Address"];
        var password = config["Email:AppPassword"];
        if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(password))
        {
            Console.WriteLine("Email settings missing");
            return false;
        }

        try
        {
            using var smtp = new SmtpClient("smtp.gmail.com", 587)
            {
                EnableSsl = true,
                Timeout = 15000,
                Credentials = new NetworkCredential(from, password.Replace(" ", ""))
            };
            using var mail = new MailMessage
            {
                From = new MailAddress(from, "Ambulance Rush"),
                Subject = subject,
                Body = body,
                SubjectEncoding = Encoding.UTF8,
                BodyEncoding = Encoding.UTF8
            };
            mail.To.Add(to);
            smtp.Send(mail);
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("Email error: " + ex.Message);
            return false;
        }
    }

    // Sends in the background: the web page does NOT wait for Gmail (used for all notifications).
    public static void SendLater(IConfiguration config, string to, string subject, string body)
    {
        if (string.IsNullOrWhiteSpace(to)) return;
        Task.Run(() => Send(config, to, subject, body));
    }

    public static bool SendOtp(IConfiguration config, string to, string code) =>
        Send(config, to, "Ambulance Rush OTP", $"Your code is {code}. It expires in 5 minutes.");

    // ---------- notifications for the patient ----------

    public static void Accepted(IConfiguration c, string to, string name, string hospital) =>
        SendLater(c, to, "Your request was accepted",
            $"Hello {name},\n\n{hospital} has accepted your emergency request and reserved a bed for you.\n" +
            "Please stay where you are. We will email you again when the ambulance is sent." + Footer);

    public static void Rejected(IConfiguration c, string to, string name, string hospital) =>
        SendLater(c, to, "Your request was not accepted",
            $"Hello {name},\n\nSorry, {hospital} could not accept your request right now.\n" +
            "Please send a new request to another hospital, or call 1122 at once." + Footer);

    public static void AmbulanceOnTheWay(IConfiguration c, string to, string name, string hospital) =>
        SendLater(c, to, "Ambulance is on the way",
            $"Hello {name},\n\nAn ambulance from {hospital} is on the way to you.\n" +
            "Please keep your phone with you and stay at the same place." + Footer);

        public static void NoAmbulance(IConfiguration c, string to, string name, string hospital) =>
        SendLater(c, to, "Ambulance not available yet",
            $"Hello {name},\n\n{hospital} has accepted your request and reserved a bed, but no ambulance is free right now.\n" +
            "Please open \"My requests\" on Ambulance Rush and choose: wait for an ambulance, or come to the hospital on your own.\n" +
            "If it is very urgent, please call 1122 now." + Footer);

    public static void Discharged(IConfiguration c, string to, string name, string hospital) =>
        SendLater(c, to, "You have been discharged",
            $"Hello {name},\n\nYou have been discharged from {hospital}. We wish you a quick recovery.\n" +
            "Please follow your doctor's advice and take your medicines on time." + Footer);

    public static void NoResponse(IConfiguration c, string to, string name, string hospital, int minutes) =>
        SendLater(c, to, "Hospital did not respond",
            $"Hello {name},\n\n{hospital} did not answer your request within {minutes} minutes, so it was closed.\n" +
            "Please send a new request to another hospital, or call 1122 at once." + Footer);
}