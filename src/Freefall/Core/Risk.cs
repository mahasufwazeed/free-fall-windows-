using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Freefall.Core;

/// Which buttons are worth a question before Freefall presses them: send, delete, buy, pay, sign in and so on.
/// The word lists are the brain's own (freefall/decide/local.py), so both ask about the same things. The brain
/// cannot see what is under the pointer when the whole screen is shared; this app can.
public static class Risk
{
    const RegexOptions Quick = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    static readonly Regex English = new("""\b(send(?:s|ing)?|sent|submit(?:s|ting)?|submissions?|repl(?:y|ies|ying)|forward(?:s|ing)?|publish(?:es|ing)?|post(?:s|ing)?|tweet(?:s|ing)?|delet(?:e|es|ing|ions?)|remov(?:e|es|ing|al)|eras(?:e|es|ing|ure)|trash(?:es|ing)?|empty(?:ing)?\s+(?:the\s+)?trash|permanently|uninstall(?:s|ing)?|format|rm\s+-rf|drop\s+table|buy(?:s|ing)?|purchas(?:e|es|ing)|pay(?:s|ing)?|payments?|checkout|plac(?:e|es|ing)\s+(?:an?\s+|the\s+|your\s+)?orders?|order\s+now|transfer(?:s|ring)?|wires?|passwords?|passcodes?|passphrases?|credentials?|(?:api|secret|private)\s+keys?|unsubscrib(?:e|es|ing)|sign(?:s|ing)?[\s-]*in|log(?:s|ging)?[\s-]*in|logins?|resend(?:s|ing)?|cancel(?:s|ing|ling)?\s+(?:my\s+|the\s+|your\s+)?(?:subscriptions?|membership|plan|account|order))\b""", Quick);
    static readonly Regex Others = new("""\b(envía|enviar|envia|manda|mandar|borra|borrar|elimina|eliminar|compra|comprar|paga|pagar|publica|publicar|transfiere|transferir|suprimir|pago|contraseña|iniciar sesión|darse de baja|darme de baja|cancelar (?:la )?suscripción|realizar pedido|enviando|envío|envíos|eliminando|eliminación|borrando|pagando|pagos|comprando|contraseñas|suprime|suprimiendo|envoie|envoyer|supprime|supprimer|efface|effacer|achète|acheter|paie|paye|payer|publie|publier|transfère|transférer|virement|soumettre|retirer|paiement|mot de passe|se connecter|connexion|se désabonner|désabonner|se désinscrire|désinscrire|commander|valider la commande|envoyez|envoyant|envoi|supprimez|supprimant|suppression|payez|payant|paiements|achetez|achat|effacez|publiez|soumettez|mots de passe|connectez-vous|désabonnez-vous|sende|senden|schick|schicke|schicken|lösche|löschen|kaufe|kaufen|bezahle|bezahlen|zahle|zahlen|veröffentliche|veröffentlichen|überweise|überweisen|absenden|abschicken|einreichen|entfernen|zahlung|passwort|kennwort|anmelden|einloggen|abbestellen|bestellen|zahlungspflichtig bestellen|sendet|versenden|versende|verschicken|löscht|löschung|kauft|kauf|bezahlung|zahlungen|passwörter|kennwörter|entferne|anmeldung|envie|apague|apagar|exclua|excluir|compre|pague|publique|transfira|senha|pagamento|finalizar compra|cancelar inscrição|enviando|envio|excluindo|exclusão|apagando|pagando|pagamentos|comprando|senhas|remover|removendo|отправь|отправить|удали|удалить|купи|купить|оплати|оплатить|опубликуй|опубликовать|переведи|перевести|отправка|удаление|стереть|оплата|пароль|войти|вход|отписаться|заказать|оформить заказ|отправки|отправляю|отправлять|отправляет|отправьте|удаления|удаляю|удалять|удаляет|удалите|оплаты|оплачиваю|оплатите|покупка|покупки|купите|пароли|пароля|паролем|войдите|отпишитесь|отписка)\b""", Quick);
    static readonly Regex Plain = new("""أرسل|ارسل|احذف|امسح|اشتر|ادفع|انشر|حذف|إرسال|ارسال|دفع|شراء|نشر|إزالة|ازالة|حوالة|تحويل الأموال|تحويل الاموال|تحويل المبلغ|تحويل مالي|كلمة المرور|كلمات المرور|كلمة السر|تسجيل الدخول|إلغاء الاشتراك|الغاء الاشتراك|يرسل|ترسل|भेज|हटा|मिटा|डिलीट|खरीद|भुगतान|सबमिट|जमा करें|पासवर्ड|लॉग इन|लॉगिन|साइन इन|सदस्यता रद्द|अनसब्सक्राइब|ऑर्डर करें|发送|删除|购买|付款|支付|发布|转账|提交|登录|登入|密码|退订|取消订阅|下单|移除|清空回收站|清空废纸篓|發送|刪除|購買|轉帳|密碼|取消訂閱|送信|送って|削除|購入|支払|投稿|送金|提出|ログイン|サインイン|パスワード|配信停止|購読解除|登録解除|注文する|注文を確定|注文確定|消去|보내|전송|삭제|구매|결제|게시|송금|제출|로그인|비밀번호|암호(?!화)|구독 취소|구독취소|수신 거부|수신거부|주문하|주문 확정|지우기|제거|탈퇴|보냈|보낼|삭제하|구입|송신""", Quick);
    static readonly Regex Hinglish = new("""\b(?:bhej(?:o|iye|ein|en|na|do|de)|bhej\s+(?:do|de|dena|dijiye|dein|den)|mitao|mitaiye|mitayein|mitana|mitaa?\s+(?:do|de|dena|dijiye|dein|den)|(?<!popup )(?<!pop-up )(?<!filter )(?<!filters )(?<!ad )(?<!ads )(?<!banner )(?<!notification )(?<!overlay )(?<!selection )(?:hatao|hataiye|hatayein|hatana|hataa?\s+(?:do|de|dena|dijiye|dein|den))|khar(?:i|ee)d(?:o|iye|ein|en|na)|khar(?:i|ee)d\s+(?:lo|lijiye|len|lein|do|dijiye|dein)|bhugtaa?n|(?<!alphabetical )(?<!ascending )(?<!descending )(?<!reverse )(?<!numerical )(?<!chronological )(?<!sahi )(?<!ulta )order\s+(?:place\s+)?(?:karo|kardo|karein|karen|kijiye|karna|kar\s+(?:do|dena|dijiye|dein|den))|jama\s+(?:karo|kardo|karein|karen|kijiye|kar\s+(?:do|dijiye|dein|den)))\b""", Quick);
    static readonly Regex BacksOut = new("""^(cancel|no|not now|don['’]?t\b.*|keep\b.*|close|back|dismiss|never mind|cancelar|cerrar|no|annuler|fermer|non|abbrechen|schließen|nein|fechar|não|отмена|отменить|закрыть|нет|إلغاء|الغاء|إغلاق|اغلاق|لا|रद्द करें|रद्द|बंद करें|नहीं|取消|关闭|關閉|否|キャンセル|閉じる|いいえ|취소|닫기|아니요|아니오)$""", Quick);
    /// Places, not actions.
    static readonly Regex Places = new("""^(sent( items| mail| messages)?|posts|trash|payments|passwords?( &| and) .*|format painter)$""", Quick);
    const string Lookalikes = "авеёзіїјкмнорстухѕԁԛԝһӏαβεηικνορτυχϲϳ", Latin = "abee3iijkmhopctyxsdqwhlabenikvoptuxcj";

    static string Normal(string s)
    {
        var o = new StringBuilder();
        foreach (var c in s.Normalize(NormalizationForm.FormKC).ToLowerInvariant())
            if (c == 'ß') o.Append("ss");
            else if (c == '_' || char.IsWhiteSpace(c)) o.Append(' ');
            else if (c is not ('\u034f' or '\u115f' or '\u1160' or '\u3164' or '\uffa0' or (>= '\ufe00' and <= '\ufe0f')) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format) o.Append(c);
        return o.ToString();
    }
    static string Bare(string s) => string.Concat(s.Replace("pagó", " ").Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).Normalize(NormalizationForm.FormC);
    static string Read(string s) => string.Concat(s.Select(c => Lookalikes.IndexOf(c) is >= 0 and var i ? Latin[i] : c));
    static bool Match(string s) => English.IsMatch(s) || Others.IsMatch(s) || Plain.IsMatch(s) || Hinglish.IsMatch(s);

    /// A word about sending, deleting, paying or signing in, also when it is disguised with lookalike letters.
    public static bool Word(string text)
    {
        var n = Normal(text);
        var b = Bare(n);
        return Match(n) || Match(b) || Match(Read(n)) || Match(Read(b));
    }

    static readonly Regex Sends = new(@"\b(?:message|messages|reply|replies|comment|chat|post|tweet|send|compose|caption|prompt|ask)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly HashSet<string> Messengers = new(StringComparer.OrdinalIgnoreCase) { "whatsapp", "telegram", "slack", "teams", "ms-teams", "discord", "signal", "messenger", "skype", "viber", "wechat", "line" };
    /// Enter in this field most likely sends what is in it.
    public static bool EnterSends(string field, string app) => Messengers.Contains(app) || app.StartsWith("whatsapp", StringComparison.OrdinalIgnoreCase) || Sends.IsMatch(field);

    // Passwords and codes, signing in, signatures, and money: the brain's always-ask kinds (freefall/safety/gate.py), and any amount.
    static readonly Regex Hands = new(string.Join('|',
        @"\bpass(?:word|code|phrase|wort|key)s?\b|\bpwd\b|\b(?:user ?name|log ?in|logon|sign ?in|credentials?|apple ?id|otp|2fa)\b|one[- ]time|two[- ]factor|verification code|auth\w* code|digit code|(?:api|secret|private|access) (?:key|token)|(?:seed|recovery) phrase|secure",
        @"signatur|\be-?sign|\bsign(?:ing|ed)?\b(?!\s*-?\s*(?:up|out|on|off)\b)|autograph|\binitials?\b",
        @"\bpay|\bbuy|purchas|check[- ]?out|\border|\bsubscri|\btrial\b|\bupgrade\b|\brent\b|\bdonat|\bbook\b|\bbooking|\btransfer|\btip\b|\bpledge|\bbid\b|\breserve\b|(?:credit|debit|bank) ?card|card ?(?:number|holder)|\bcv[vc]|security code|\biban\b|\bexpir|\bwithdraw|\bdeposit|\binvest|\bsell\b|\btrade\b",
        @"[$€£¥₹₽₩₺]\s*\d|\d\s*[$€£¥₹₽₩₺]|\b(?:usd|eur|gbp|jpy|inr|pkr|rs\.?|rub|chf|cad|aud|dollars?|euros?|pounds?|rupees?)\b",
        @"kennw|wachtw|contrase|\bsenha|mot de passe|iniciar sesi|connecter|anmeld|einlogg|unterschr|\bfirm(?:ar|a|e)\b|assin(?:ar|e)|kaufen|bezahl|bestell|acheter|payer|command(?:er|e)|compr(?:ar|a)|pag(?:ar|a|o)\b|acquist",
        "парол|войти|вход|подпис|оплат|купить|заказ|كلمة المرور|كلمة السر|تسجيل الدخول|توقيع|دفع|ادفع|شراء|اشتر|حوالة|पासवर्ड|लॉग|भुगतान|खरीद|हस्ताक्षर|پاس ورڈ|ادائیگی|خرید|密码|密碼|登录|登入|支付|付款|购买|購買|签名|パスワード|ログイン|支払|購入|署名|비밀번호|로그인|결제|구매|서명"), Quick);
    static readonly Regex Pin = new(@"\bPIN\b");
    /// A yes that was only heard is not enough for these: a video, another person or a mistake could have said it.
    public static bool HandsOnly(string question)
    {
        var n = Normal(question);
        var split = Normal(Regex.Replace(question, "(?<=[a-z0-9])(?=[A-Z])|[-]", " "));
        return Pin.IsMatch(question) || Hands.IsMatch(n) || Hands.IsMatch(Bare(n)) || Hands.IsMatch(Read(n)) || Hands.IsMatch(split);
    }

    /// Whether pressing the control called `name` needs a yes. `dialog` is the text of the dialog it is in, if any:
    /// OK under "Delete Report 12?" asks, Cancel there does not.
    public static bool Press(string name, string? dialog = null)
    {
        name = name.Trim();
        if (name.Length is > 0 and <= 200 && Word(name) && !Places.IsMatch(Normal(name))) return true;
        return dialog is { Length: > 0 } && Word(dialog) && !BacksOut.IsMatch(name);
    }
}
