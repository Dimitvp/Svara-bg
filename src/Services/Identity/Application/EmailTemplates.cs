using System.Net;

namespace Svara.Identity.Application;

// Table-based, inline-styled markup only - no external images or <style> reliance,
// so the layout survives Outlook's Word rendering engine and clients that block
// remote images by default.
public static class EmailTemplates
{
    private const string Bg       = "#07080f";
    private const string Panel    = "#0d1117";
    private const string Ink      = "#f8fafc";
    private const string Smoke    = "#94a3b8";
    private const string Amber    = "#f59e0b";
    private const string Blue     = "#60a5fa";
    private const string Border   = "#242938";
    private const string Heading  = "font-family:Georgia,'Times New Roman',serif;";
    private const string Body     = "font-family:Arial,Helvetica,sans-serif;";

    public static (string Subject, string Html) WelcomeConfirmation(string displayName, string confirmUrl)
    {
        var name = WebUtility.HtmlEncode(displayName);
        var content = $"""
            <p style="{Body}font-size:15px;line-height:1.6;color:{Ink};margin:0 0 16px;">Здравей, <strong>{name}</strong>,</p>
            <p style="{Body}font-size:15px;line-height:1.6;color:{Ink};margin:0 0 16px;">
              Добре дошъл в <strong style="color:{Amber};">Свара.bg</strong> - онлайн дома на истинската
              българска Свара! Радваме се, че реши да седнеш на масата с нас.
            </p>
            <p style="{Body}font-size:15px;line-height:1.6;color:{Ink};margin:0 0 16px;">
              Остава само една стъпка, за да завършиш регистрацията си и да не пропускаш важни
              известия за акаунта си - потвърди своя имейл адрес:
            </p>
            {Button("Потвърди имейла си", confirmUrl)}
            <p style="{Body}font-size:13px;line-height:1.5;color:{Smoke};margin:8px 0 16px;">
              Ако бутонът не работи, копирай и постави този линк в браузъра си:<br/>
              <a href="{confirmUrl}" style="color:{Blue};word-break:break-all;">{confirmUrl}</a>
            </p>
            <p style="{Body}font-size:13px;line-height:1.5;color:{Smoke};margin:0;">
              Ако не си създавал/а акаунт в Свара.bg, просто пренебрегни този имейл - няма да се случи нищо.
            </p>
            """;

        return ("Добре дошъл в Свара.bg - потвърди имейла си", Layout("Потвърди имейла си, за да завършиш регистрацията", content));
    }

    public static (string Subject, string Html) BetaNotice(string displayName)
    {
        var name = WebUtility.HtmlEncode(displayName);
        var content = $"""
            <p style="{Body}font-size:15px;line-height:1.6;color:{Ink};margin:0 0 16px;">Здравей, <strong>{name}</strong>,</p>
            <p style="{Body}font-size:15px;line-height:1.6;color:{Ink};margin:0 0 16px;">
              Благодарим ти, че си сред първите играчи в <strong style="color:{Amber};">Свара.bg</strong>!
              Искаме да сме напълно честни с теб - точно сега платформата е в жива, активна разработка.
              Можеш да играеш пълноценно още отсега, но е възможно тук-там да срещнеш дребни бъгове
              или неща, които все още доизглаждаме.
            </p>
            <p style="{Body}font-size:15px;line-height:1.6;color:{Ink};margin:0 0 16px;">
              Съзнателно изчакваме с официалната рекламна кампания, докато не сме сигурни, че всичко
              работи гладко - затова засега сайтът тихо приема играчи, а ти си сред малкото хора,
              които го виждат отблизо в тази ранна фаза.
            </p>
            <p style="{Body}font-size:15px;line-height:1.6;color:{Ink};margin:0 0 16px;">
              Ще сме ти изключително благодарни, ако ни пишеш на
              <a href="mailto:contact@svara.bg" style="color:{Blue};">contact@svara.bg</a> за всичко,
              което забележиш - грешка, бавна страница или просто идея за подобрение. Всяко съобщение
              ни помага да направим Свара.bg по-добра, преди да я покажем на света.
            </p>
            <p style="{Body}font-size:15px;line-height:1.6;color:{Ink};margin:0;">
              Благодарим ти за търпението и добре дошъл в тесния кръг на първите ни играчи!
            </p>
            """;

        return ("Свара.bg расте - няколко думи, преди да продължиш", Layout("Все още сме в активна разработка - благодарим за търпението", content));
    }

    public static (string Subject, string Html) CorrectedConfirmationLink(string displayName, string confirmUrl)
    {
        var name = WebUtility.HtmlEncode(displayName);
        var content = $"""
            <p style="{Body}font-size:15px;line-height:1.6;color:{Ink};margin:0 0 16px;">Здравей, <strong>{name}</strong>,</p>
            <p style="{Body}font-size:15px;line-height:1.6;color:{Ink};margin:0 0 16px;">
              Извиняваме се - линкът за потвърждение на имейла в предишното ни съобщение не
              работеше правилно заради техническа грешка от наша страна. Ето изправен, работещ линк:
            </p>
            {Button("Потвърди имейла си", confirmUrl)}
            <p style="{Body}font-size:13px;line-height:1.5;color:{Smoke};margin:8px 0 16px;">
              Ако бутонът не работи, копирай и постави този линк в браузъра си:<br/>
              <a href="{confirmUrl}" style="color:{Blue};word-break:break-all;">{confirmUrl}</a>
            </p>
            <p style="{Body}font-size:13px;line-height:1.5;color:{Smoke};margin:0;">
              Извиняваме се за неудобството.
            </p>
            """;

        return ("Поправка: работещ линк за потвърждение на имейла в Свара.bg", Layout("Извинение и поправен линк за потвърждение", content));
    }

    // Follow-up to BetaNotice: that email told early players the public launch was on hold
    // until things were stable, so this one tells them it is, and proposes a shared evening
    // hour so returning players actually find each other at the tables.
    public static (string Subject, string Html) LaunchInvitation(string displayName, string siteUrl, string meetupHour)
    {
        var name = WebUtility.HtmlEncode(displayName);
        var hour = WebUtility.HtmlEncode(meetupHour);
        var content = $"""
            <p style="{Body}font-size:15px;line-height:1.6;color:{Ink};margin:0 0 16px;">Здравей, <strong>{name}</strong>,</p>
            <p style="{Body}font-size:15px;line-height:1.6;color:{Ink};margin:0 0 16px;">
              Когато се регистрира, ти обещахме да ти пишем, щом <strong style="color:{Amber};">Свара.bg</strong>
              е напълно готова. Моментът дойде! През последните седмици изгладихме играта, поправихме
              грешките, които ни докладвахте, и добавихме доста нови неща:
            </p>
            {Bullet("Игра от телефона", "масата вече е пригодена за мобилен екран, включително вертикално.")}
            {Bullet("Винаги има с кого да играеш", "на общите маси сядат ботове, които отстъпват мястото си, щом дойдат истински играчи.")}
            {Bullet("Чат на масата", "за закачки, поздрави и реванши.")}
            {Bullet("Безплатни чипове всеки ден", "за да не останеш никога без игра.")}
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="margin:20px 0;">
              <tr>
                <td align="center" style="padding:20px 16px;border:1px solid {Amber};border-radius:6px;">
                  <p style="{Body}font-size:13px;letter-spacing:0.08em;text-transform:uppercase;color:{Smoke};margin:0 0 6px;">
                    Да се засечем на масата
                  </p>
                  <p style="{Heading}font-size:28px;font-weight:bold;color:{Amber};margin:0 0 6px;">
                    Всяка вечер в {hour}
                  </p>
                  <p style="{Body}font-size:14px;line-height:1.5;color:{Ink};margin:0;">
                    Свара е най-хубава с живи хора. Влез по това време и ще намериш компания.
                  </p>
                </td>
              </tr>
            </table>
            {Button("Към масата", siteUrl)}
            <p style="{Body}font-size:15px;line-height:1.6;color:{Ink};margin:0 0 16px;">
              Доведи и приятелите си - колкото повече сме, толкова по-интересно става. Ако нещо не
              работи както трябва, пиши ни на
              <a href="mailto:contact@svara.bg" style="color:{Blue};">contact@svara.bg</a>.
            </p>
            <p style="{Body}font-size:15px;line-height:1.6;color:{Ink};margin:0;">
              Благодарим ти, че беше с нас от самото начало. До довечера!
            </p>
            """;

        return ($"Свара.bg е готова - ела на масата довечера в {meetupHour}",
            Layout("Обещахме да ти пишем, когато всичко е готово. Ето го.", content));
    }

    private static string Bullet(string title, string text) => $"""
        <table role="presentation" cellpadding="0" cellspacing="0" border="0" style="margin:0 0 10px;">
          <tr>
            <td valign="top" style="{Body}font-size:15px;line-height:1.6;color:{Amber};padding:0 10px 0 4px;">&clubs;</td>
            <td style="{Body}font-size:15px;line-height:1.6;color:{Ink};">
              <strong>{title}</strong> - {text}
            </td>
          </tr>
        </table>
        """;

    private static string Button(string label, string url) => $"""
        <table role="presentation" cellpadding="0" cellspacing="0" border="0" style="margin:8px 0 20px;">
          <tr>
            <td bgcolor="{Amber}" style="border-radius:4px;">
              <a href="{url}" style="{Body}display:inline-block;padding:14px 28px;font-weight:bold;font-size:14px;
                letter-spacing:0.06em;text-transform:uppercase;color:#1a0f00;text-decoration:none;border-radius:4px;">
                {label}
              </a>
            </td>
          </tr>
        </table>
        """;

    private static string CardBox(string rank, string suit, string suitColor, string rotate) => $"""
        <td style="padding:0 4px;">
          <table role="presentation" cellpadding="0" cellspacing="0" border="0"
                 style="width:52px;height:72px;background:{Panel};border:1px solid {Border};
                        border-radius:6px;transform:rotate({rotate});">
            <tr>
              <td align="center" valign="middle" style="{Heading}font-size:20px;font-weight:bold;color:{Ink};height:72px;">
                {rank}<br/><span style="color:{suitColor};font-size:16px;">{suit}</span>
              </td>
            </tr>
          </table>
        </td>
        """;

    private static string Layout(string preheader, string bodyHtml) => $"""
        <!DOCTYPE html>
        <html lang="bg">
        <head>
          <meta charset="utf-8" />
          <meta name="viewport" content="width=device-width, initial-scale=1.0" />
          <title>Свара.bg</title>
        </head>
        <body style="margin:0;padding:0;background:{Bg};">
          <div style="display:none;max-height:0;overflow:hidden;opacity:0;">{WebUtility.HtmlEncode(preheader)}</div>
          <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="background:{Bg};">
            <tr>
              <td align="center" style="padding:32px 16px;">
                <table role="presentation" width="480" cellpadding="0" cellspacing="0" border="0"
                       style="max-width:480px;width:100%;background:{Panel};border:1px solid {Border};border-radius:8px;overflow:hidden;">
                  <tr>
                    <td align="center" style="padding:32px 32px 8px;">
                      <table role="presentation" cellpadding="0" cellspacing="0" border="0"><tr>
                        {CardBox("A", "&spades;", Ink, "-8deg")}
                        {CardBox("7", "&clubs;", Blue, "0deg")}
                        {CardBox("K", "&hearts;", "#fca5a5", "8deg")}
                      </tr></table>
                    </td>
                  </tr>
                  <tr>
                    <td align="center" style="padding:12px 32px 24px;">
                      <div style="{Heading}font-size:22px;font-weight:bold;letter-spacing:0.08em;text-transform:uppercase;color:{Ink};">
                        Свара<span style="color:{Amber};">.bg</span>
                      </div>
                    </td>
                  </tr>
                  <tr><td style="border-top:1px solid {Border};"></td></tr>
                  <tr>
                    <td style="padding:28px 32px;">
                      {bodyHtml}
                    </td>
                  </tr>
                  <tr><td style="border-top:1px solid {Border};"></td></tr>
                  <tr>
                    <td align="center" style="padding:20px 32px;">
                      <p style="{Body}font-size:12px;line-height:1.5;color:{Smoke};margin:0;">
                        Получаваш този имейл, защото имаш регистриран акаунт в Свара.bg.<br/>
                        <a href="mailto:contact@svara.bg" style="color:{Smoke};">contact@svara.bg</a> · &copy; {DateTime.UtcNow.Year} Свара.bg
                      </p>
                    </td>
                  </tr>
                </table>
              </td>
            </tr>
          </table>
        </body>
        </html>
        """;
}
