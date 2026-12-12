using System.Net;
using System.Net.Mail;

namespace AmbulanceRush.Helpers;

public static class EmailSender
{
    public static bool SendOtp(IConfiguration config, string to, string code)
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
                Credentials = new NetworkCredential(from, password.Replace(" ", ""))
            };
            using var mail = new MailMessage(from, to, "Ambulance Rush OTP",
                $"Your code is {code}. It expires in 5 minutes.");
            smtp.Send(mail);
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("Email error: " + ex.Message);
            return false;
        }
    }
}