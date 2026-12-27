using Freefall.Core;

namespace Freefall.Tests;

/// Timers, reminders and sums, as they are said.
static class Clocks
{
    public static void Run(Action<string, bool, object?> check)
    {
        void Is(string what, string? want, string? got) => check($"clock: {what}", want == got, got ?? "nothing");

        foreach (var (said, want) in new (string, string)[]
        {
            ("set a timer for ten minutes", "set a timer for 10 minutes"), ("two hundred and forty", "240"), ("twenty five", "25"), ("twenty-five", "25"), ("one thousand two hundred", "1200"), ("three point one four", "3.14"), ("a hundred and five", "105"),
            ("five thirty", "5 30"), ("nineteen ninety", "19 90"), ("one two three", "1 2 3"), ("two million", "2000000"), ("someone and one", "someone and 1"), ("a timer", "a timer"), ("fifty and ten", "50 and 10"), ("one hour and twenty minutes", "1 hour and 20 minutes"),
        }) Is($"“{said}” in digits", want, Reckon.Digits(said));

        foreach (var (said, want) in new (string, string?)[]
        {
            ("what is fifteen times seven", "15 × 7 = 105"), ("what's 15 percent of 240", "15% of 240 = 36"), ("What is 12.5 % of 80?", "12.5% of 80 = 10"), ("calculate three plus four times two", "3 + 4 × 2 = 11"), ("how much is a hundred minus thirty seven", "100 - 37 = 63"),
            ("what is the square root of one hundred forty four", "√144 = 12"), ("what is five squared", "5^2 = 25"), ("two to the power of ten", "2^10 = 1,024"), ("twelve divided by five", "12 ÷ 5 = 2.4"), ("what is 1 divided by 3", "1 ÷ 3 = 0.333333"), ("7 x 8", "7 × 8 = 56"), ("12 * 12", "12 × 12 = 144"),
            ("what is (3 + 4) * 2", "(3 + 4) × 2 = 14"), ("1,200 + 300", "1200 + 300 = 1,500"), ("what is 10 divided by zero", "Nothing can be divided by zero"), ("what is half of 90", "0.5 × 90 = 45"),
            ("how many centimetres in 5 inches", "5 inches = 12.7 cm"), ("convert ten miles to kilometres", "10 miles = 16.0934 km"), ("what is 70 fahrenheit in celsius", "70 °F = 21.1111 °C"), ("100 degrees celsius in fahrenheit", "100 °C = 212 °F"), ("5 kg in pounds", "5 kg = 11.0231 pounds"), ("how many minutes are in a day", "1 day = 1,440 minutes"), ("one mile in feet", "1 mile = 5,280 feet"), ("12 inches in feet", "12 inches = 1 foot"), ("1 gallon in cups", "1 gallon (US) = 16 cups (US)"),
            ("what is 200 plus 10 percent", "200 + 10% = 220"), ("200 - 15%", "200 - 15% = 170"), ("what is 50 + 20% of 30", "50 + 20% of 30 = 56"), ("what is 5 plus 10 percent plus 1", "5 + 10% + 1 = 6.5"), ("what is ten to the power of 999", "That number is too large"), ("what is 5 over (3 - 3)", "Nothing can be divided by zero"), ("what is 20 percent", null), ("20 percent battery", null),
            ("what is five", null), ("24/7", null), ("044-2345678", null), ("what is on my screen", null), ("open calculator", null), ("5 people in a car", null), ("what is the time", null), ("windows 11", null), ("what is 5 kg in miles", null), ("page 5 of 7", null), ("what is 5 plus", null), ("play track 5", null), ("2024-12-24", null),
        }) Is($"“{said}”", want, Reckon.Answer(said));
        Is("a sum aloud", "15 times 7 is 105", Reckon.Aloud("15 × 7 = 105"));

        foreach (var (said, want) in new (string, int?)[]
        {
            ("ten minutes", 600), ("an hour and a half", 5400), ("half an hour", 1800), ("one hour and twenty minutes", 4800), ("90 seconds", 90), ("2 and a half minutes", 150), ("a minute", 60), ("quarter of an hour", 900), ("1 h 5 min", 3900), ("ten", null), ("minutes", null), ("ten minutes later we", null), ("", null),
        }) Is($"“{said}” is", want?.ToString(), Alarms.Seconds(said)?.ToString());
        Is("said back", "1 hour 20 minutes, 1 minute 30 seconds, 45 seconds", $"{Alarms.Span(4800)}, {Alarms.Span(90)}, {Alarms.Span(45)}");

        // A Sunday, ten past two in the afternoon
        var now = new DateTime(2026, 12, 27, 14, 10, 0);
        foreach (var (said, want) in new (string, string?)[]
        {
            ("at 5", "27 17:00"), ("at 2", "28 02:00"), ("at five thirty", "27 17:30"), ("at 5 pm", "27 17:00"), ("at 5 a.m.", "28 05:00"), ("at 17:45", "27 17:45"), ("at half past three", "27 15:30"), ("quarter to six", "27 17:45"), ("at ten past 4", "27 16:10"), ("at 10 past 4", "27 16:10"), ("tomorrow at 9", "28 09:00"), ("tomorrow at 5", "28 17:00"),
            ("tomorrow", "28 09:00"), ("tomorrow morning at 6", "28 06:00"), ("tomorrow evening", "28 18:00"), ("tonight", "27 20:00"), ("tonight at 9", "27 21:00"), ("on friday at 6 pm", "01 18:00"), ("on sunday", "03 09:00"), ("in 20 minutes", "27 14:30"), ("in an hour and a half", "27 15:40"), ("at noon", "28 12:00"), ("at midnight", "28 00:00"), ("7 o'clock", "27 19:00"),
            ("at 7 in the morning", "28 07:00"), ("at 8 tomorrow", "28 08:00"), ("this evening at 7", "27 19:00"), ("at 12", "28 00:00"), ("at 25", null), ("today at 9 am", null), ("today at 2", null), ("today at 3", "27 15:00"), ("at the office", null), ("five", "27 17:00"), ("10 minutes from now", "27 14:20"),
        }) Is($"“{said}” on a Sunday at 14:10", want, Alarms.When(said, now)?.ToString("dd HH:mm"));

        var at = Around.Nothing with { Clock = now };
        string? Read(string s) => Quick.Parse(s, at) is { } q ? string.Join(" + ", q.Select(x => $"{x.What}{(x.Text.Length > 0 ? $":{x.Text}" : "")}{(x.N != 0 ? $" {x.N}" : "")}{(x.At is { } t ? $" @{t:dd HH:mm}" : "")}{(x.All ? " all" : "")}")) : null;
        foreach (var (said, want) in new (string, string?)[]
        {
            ("Set a timer for ten minutes", "Timer 600"), ("Set a timer for ten minutes.", "Timer 600"), ("Hey Freefall, set a timer for 5 minutes please", "Timer 300"), ("ten minute timer", "Timer 600"), ("start a 90-second timer", "Timer 90"), ("set a pizza timer for 12 minutes", "Timer:pizza 720"), ("set a timer for one hour and twenty minutes for the bread", "Timer:bread 4800"), ("timer 3 minutes", "Timer 180"),
            ("Remind me to call Anna at 5 pm", "Remind:call Anna @27 17:00"), ("remind me at half past six to take the bread out", "Remind:take the bread out @27 18:30"), ("remind me in 20 minutes to check the oven", "Remind:check the oven @27 14:30"), ("remind me to check the oven in twenty minutes", "Remind:check the oven @27 14:30"), ("remind me tomorrow to pay the rent", "Remind:pay the rent @28 09:00"),
            ("Remind me to pay the rent tomorrow at 9 am", "Remind:pay the rent @28 09:00"), ("remind me to buy milk", "Remind:buy milk"), ("set a reminder for 5 to water the plants", "Remind:water the plants @27 17:00"), ("remind me about the meeting on friday at 10 am", "Remind:the meeting @01 10:00"),
            ("wake me up at 7", "Remind @27 19:00"), ("set an alarm for 6:30 am", "Remind @28 06:30"), ("set an alarm for tomorrow at 7", "Remind @28 07:00"), ("how much time is left", "Alarms"), ("how long is left on the timer", "Alarms"), ("what are my reminders", "Alarms"), ("show my timers", "Alarms"),
            ("cancel the timer", "NoAlarm:timer"), ("stop the timer", "NoAlarm:timer"), ("cancel all timers", "NoAlarm:timer all"), ("delete the pizza timer", "NoAlarm:timer pizza"), ("turn off the alarm", "NoAlarm:alarm"), ("snooze", "Snooze 300"), ("snooze for ten minutes", "Snooze 600"),
            ("what is 5 times 5", "Sum:5 × 5 = 25"), ("cancel", "Stop"), ("stop", "Stop"), ("open the timer app", null), ("remind me what we talked about", null), ("write a reminder to Anna", null), ("set a timer", null), ("volume 40", "Volume 40"), ("mute", "Mute"), ("what time is it", "Time"),
            ("mute and set a timer for 5 minutes", "Mute + Timer 300"),
            ("10 நிமிடத்துக்கு டைமர் வை", "Timer 600"), ("பத்து நிமிஷம் டைமர் போடு", "Timer 600"), ("5 minutes டைமர் செட் பண்ணு", "Timer 300"), ("அரை மணி நேரம் டைமர் வை", "Timer 1800"), ("டைமர் கேன்சல் பண்ணு", "NoAlarm:timer"), ("இன்னும் எவ்வளவு நேரம் இருக்கு", "Alarms"), ("நாளைக்கு காலையில 7 மணிக்கு அலாரம் வை", "Remind @28 07:00"), ("சாயங்காலம் 5 மணிக்கு அம்மா பத்தி ஞாபகப்படுத்து", "Remind:அம்மா பத்தி @27 17:00"),
        }) Is($"“{said}”", want, Read(said));
        check("clock: no page may set a reminder", Quick.FromLine("system set a timer for 10 minutes") is null && Quick.FromLine("system cancel all reminders") is null, null);

        foreach (var (t, want) in new (string, string)[]
        {
            ("Timer set: 10 minutes", "டைமர் வைத்துவிட்டேன்: 10 நிமிடம்"), ("Timer: 1 hour 20 minutes are over", "டைமர்: 1 மணி நேரம் 20 நிமிடம் முடிந்தது"), ("4 minutes 30 seconds left", "இன்னும் 4 நிமிடம் 30 விநாடி"), ("When should I remind you?", "எப்போது ஞாபகப்படுத்த வேண்டும்?"), ("I will remind you today at 17:00: அம்மா", "இன்று 17:00 மணிக்கு ஞாபகப்படுத்துகிறேன்: அம்மா"),
        }) Is($"“{t}” in Tamil", want, Tongue.Put(t, "ta"));
        Is("a timer says what it was", "Pizza: 12 minutes are over; Timer: 1 minute is over", $"{new Alarm { Text = "pizza", Seconds = 720 }.Rings}; {new Alarm { Seconds = 60 }.Rings}");

        // They survive a restart
        var a = Alarms.Load();
        a.Remove(_ => true);
        a.Add(new() { Kind = "reminder", Text = "later", At = now.AddHours(3) });
        a.Add(new() { Kind = "timer", Seconds = 60, At = now.AddMinutes(1) });
        var b = Alarms.Load();
        check("clock: kept in a file, the next one first", b.All.Count == 2 && b.All[0].Kind == "timer" && b.All[1].Text == "later" && b.All[1].At == now.AddHours(3), b.All.Count);
        a.Remove(_ => true);

        // The tones: soft, no click at either end
        foreach (var (name, pcm) in new[] { ("listening", Tones.Listening), ("over", Tones.Over), ("bell", Tones.Bell) })
        {
            var s = Enumerable.Range(0, pcm.Length / 2).Select(i => (int)BitConverter.ToInt16(pcm, i * 2)).ToArray();
            check($"clock: the tone “{name}” is soft and has no click", s.Max(Math.Abs) is > 1500 and < 12000 && Math.Abs(s[0]) < 200 && Math.Abs(s[^1]) < 300 && Enumerable.Range(1, s.Length - 1).Max(i => Math.Abs(s[i] - s[i - 1])) < 5200, $"{s.Max(Math.Abs)}, {s[0]}, {s[^1]}, {Enumerable.Range(1, s.Length - 1).Max(i => Math.Abs(s[i] - s[i - 1]))}");
        }
    }
}
