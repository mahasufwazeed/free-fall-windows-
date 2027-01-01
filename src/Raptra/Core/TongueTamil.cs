using System.Globalization;
using System.Text.RegularExpressions;

namespace Raptra.Core;

/// Everything the PC says by itself, without a model, in Tamil. The instant commands know Tamil, so their answers do, too.
public static partial class Tongue
{
    static readonly Dictionary<string, string> Tamils = """
        I am watching. Do it once, then say “done”|பார்க்கிறேன். ஒரு தடவை செய்யுங்கள், பிறகு “முடிஞ்சுது” என்று சொல்லுங்கள்
        in Private mode Raptra looks at one app only, so it cannot watch you|Private mode-ல் Raptra ஒரே ஒரு ஆப்பை மட்டும் பார்க்கும், அதனால் நீங்கள் செய்வதைக் கவனிக்க முடியாது
        the PC is locked|கணினி பூட்டியிருக்கிறது
        Raptra may not notice the mouse and keyboard on this PC|இந்தக் கணினியில் மவுஸையும் கீபோர்டையும் கவனிக்க Raptra-வுக்கு அனுமதி இல்லை
        Raptra is not ready yet|Raptra இன்னும் தயாராகவில்லை
        Raptra is still doing the rows of a table|Raptra இன்னும் ஒரு டேபிளின் வரிசைகளைச் செய்துகொண்டிருக்கிறது
        nothing was being watched. Say “watch me” first|நான் எதையும் கவனிக்கவில்லை. முதலில் “நான் செய்வதைப் பார்” என்று சொல்லுங்கள்
        I saw nothing that I could do again. Say “watch me”, then click and type as usual|மறுபடியும் செய்யக்கூடிய எதையும் நான் பார்க்கவில்லை. “நான் செய்வதைப் பார்” என்று சொல்லிவிட்டு வழக்கம்போல் கிளிக் செய்து எழுதுங்கள்
        I saw nothing that I could do again|மறுபடியும் செய்யக்கூடிய எதையும் நான் பார்க்கவில்லை
        I stopped watching|கவனிப்பதை நிறுத்திவிட்டேன்
        there is nothing to keep. Say “watch me” first|சேமிக்க எதுவும் இல்லை. முதலில் “நான் செய்வதைப் பார்” என்று சொல்லுங்கள்
        There is nothing to do again. Say “watch me”, do it once, and say “done”|மறுபடியும் செய்ய எதுவும் இல்லை. “நான் செய்வதைப் பார்” என்று சொல்லி, ஒரு தடவை செய்து, “முடிஞ்சுது” என்று சொல்லுங்கள்
        Which table? Say it with its name, such as “do that for every row in Contacts”|எந்த டேபிள்? அதன் பெயரோடு சொல்லுங்கள், உதாரணமாக “Contacts-ல ஒவ்வொரு வரிசைக்கும் இதை பண்ணு”
        The table could not be opened. Is it open in another program?|டேபிளைத் திறக்க முடியவில்லை. வேறு ப்ரோக்ராமில் திறந்திருக்கிறதா?
        In Guide mode Raptra shows and does not click. Choose another mode first|Guide mode-ல் Raptra காட்டும், கிளிக் செய்யாது. முதலில் வேறு mode-ஐத் தேர்ந்தெடுக்கவும்
        Raptra is not ready for that yet|அதற்கு Raptra இன்னும் தயாராகவில்லை
        Done for 1 row|1 வரிசை முடிந்தது
        Watch what you do|நீங்கள் செய்வதைக் கவனி
        Learn it|கற்றுக்கொள்
        Forget what I saw|பார்த்ததை மற
        Save it as a workflow|ஒர்க்ஃப்ளோவாகச் சேமி
        Do it again|மறுபடியும் செய்
        Do it for every row|ஒவ்வொரு வரிசைக்கும் செய்
        Show the numbers|எண்களைக் காட்டு
        Hide the numbers|எண்களை மறை
        The numbers are gone|எண்களை எடுத்துவிட்டேன்
        There are no numbers to hide|மறைக்க எண்கள் எதுவும் இல்லை
        numbers are not shown in Private mode|Private mode-ல் எண்களைக் காட்ட முடியாது
        the brain is not connected|மாடல் இணைப்பில் இல்லை
        the display is locked|டிஸ்ப்ளே பூட்டியிருக்கிறது
        this window does not say what can be pressed in it|இந்த விண்டோவில் எதை அழுத்தலாம் என்று அது சொல்லவில்லை
        Send out the pack|குழுவை அனுப்பு
        Look at the pack|குழுவைப் பார்
        Call back the pack|குழுவைத் திரும்ப அழை
        No pack is out|குழு எதுவும் வெளியில் இல்லை
        The pack is called back|குழுவைத் திரும்ப அழைத்துவிட்டேன்
        the pack is already out. Wait until it is back, or say “stop the pack”|குழு ஏற்கனவே வேலை செய்கிறது. அது முடியும்வரை காத்திருங்கள், அல்லது “stop the pack” என்று சொல்லுங்கள்
        the pack needs a model, and none is connected. Open Settings > Models|குழுவுக்கு ஒரு மாடல் வேண்டும், ஆனால் எதுவும் இணைக்கப்படவில்லை. Settings > Models திறக்கவும்
        no folder is open in front. Say which one, such as “in Downloads”|முன்னால் எந்த ஃபோல்டரும் திறந்திருக்கவில்லை. எது என்று சொல்லுங்கள், உதாரணமாக “in Downloads”
        Raptra waits for another answer first|Raptra முதலில் வேறு ஒரு பதிலுக்குக் காத்திருக்கிறது
        the model is not connected any more|மாடல் இப்போது இணைப்பில் இல்லை
        Listening|கேட்கிறேன்
        Thinking|யோசிக்கிறேன்
        Working|வேலை நடக்கிறது
        Waiting for you|உங்கள் பதிலுக்குக் காத்திருக்கிறேன்
        Paused|இடைநிறுத்தம்
        Needs a look|கவனிக்க வேண்டும்
        Done|முடிந்தது
        Set an alarm|அலாரம் வை
        Set a reminder|ஞாபகப்படுத்து
        Look at the timers and reminders|டைமர்களைப் பார்
        Cancel the timer|டைமரை ரத்து செய்
        Keep watch|கவனித்துக்கொண்டிரு
        Look at what is watched|எதைக் கவனிக்கிறேன் என்று பார்
        Stop keeping watch|கவனிப்பதை நிறுத்து
        I am not keeping watch for anything|நான் இப்போது எதையும் கவனிக்கவில்லை
        I am not keeping watch for that|அதை நான் கவனிக்கவில்லை
        I can only look at the screen when a model is connected. Open Settings > Models|மாடல் இணைந்திருந்தால்தான் திரையைப் பார்க்க முடியும். Settings > Models திறக்கவும்
        The model did not answer|மாடல் பதில் சொல்லவில்லை
        The battery is full|பேட்டரி முழுவதும் சார்ஜ் ஆகிவிட்டது
        The download has ended, but there is no new file. It may have been cancelled|டவுன்லோட் நின்றுவிட்டது, ஆனால் புதிய ஃபைல் எதுவும் இல்லை. ரத்து செய்யப்பட்டிருக்கலாம்
        The PC is locked, so I cannot see it right now|கணினி பூட்டியிருக்கிறது, அதனால் இப்போது பார்க்க முடியவில்லை
        The model is not connected right now|மாடல் இப்போது இணைப்பில் இல்லை
        What you waited for|நீங்கள் காத்திருந்தது
        What you waited for has happened|நீங்கள் காத்திருந்தது நடந்துவிட்டது
        Timer|டைமர்
        Alarm|அலாரம்
        Reminder|ஞாபகம்
        Raptra asks|Raptra கேட்கிறது
        Raptra has a question|Raptra ஒன்று கேட்கிறது
        I found no file like that|அப்படி எந்த ஃபைலும் கிடைக்கவில்லை
        No phone is linked. Link one in Settings > Phone|ஃபோன் எதுவும் இணைக்கப்படவில்லை. Settings > Phone மூலம் இணைக்கவும்
        No phone is connected yet|ஃபோன் எதுவும் இன்னும் இணைக்கப்படவில்லை
        There is nothing on the clipboard that can be sent|அனுப்புவதற்கு கிளிப்போர்டில் எதுவும் இல்லை
        A whole folder cannot go to the phone. Select the files in it|முழு ஃபோல்டரை அனுப்ப முடியாது. அதிலுள்ள ஃபைல்களைத் தேர்ந்தெடுக்கவும்
        Not all of the files came, so Raptra did not begin|எல்லா ஃபைல்களும் வரவில்லை, அதனால் Raptra தொடங்கவில்லை
        Cancel the alarm|அலாரத்தை ரத்து செய்
        Cancel the reminder|ஞாபகத்தை ரத்து செய்
        Work it out|கணக்குப் போடு
        When should I remind you?|எப்போது ஞாபகப்படுத்த வேண்டும்?
        No reminder then|சரி, ஞாபகப்படுத்த மாட்டேன்
        That number is too large|அந்த எண் மிகப் பெரியது
        Nothing can be divided by zero|எந்த எண்ணையும் பூஜ்ஜியத்தால் வகுக்க முடியாது
        No timers and no reminders|டைமரும் இல்லை, ஞாபகமும் இல்லை
        Nothing is ringing|எதுவும் ஒலிக்கவில்லை
        Something is due. Unlock the display to see it|ஒரு ஞாபகம் இருக்கிறது. பார்க்க டிஸ்ப்ளேவைத் திறக்கவும்
        I did not get that. Please say it again|புரியவில்லை. மறுபடியும் சொல்லுங்கள்
        Please click for this one|இதற்குக் கிளிக் செய்யவும்
        The rest is on the screen|மீதி திரையில் இருக்கிறது
        Say “do it now” or “no”|“இப்பவே பண்ணு” அல்லது “வேண்டாம்” என்று சொல்லுங்கள்
        Please look at the deck. I need your permission first|Raptra சாளரத்தைப் பாருங்கள். முதலில் உங்கள் அனுமதி வேண்டும்
        Starting|தொடங்குகிறது
        Not connected|இணைப்பு இல்லை
        Ready|தயார்
        Cancelled|ரத்து செய்யப்பட்டது
        Sound off|ஒலி நிறுத்தப்பட்டது
        Sound on|ஒலி இயக்கப்பட்டது
        Volume up|ஒலியைக் கூட்டு
        Volume down|ஒலியைக் குறை
        Brightness up|வெளிச்சத்தைக் கூட்டு
        Brightness down|வெளிச்சத்தைக் குறை
        Mute|ஒலியை நிறுத்து
        Unmute|ஒலியை இயக்கு
        Play|பாட்டு ஓடுகிறது
        Pause|பாட்டு நின்றது
        Next track|அடுத்த பாட்டு
        Previous track|முந்தைய பாட்டு
        Desktop|டெஸ்க்டாப்
        Locked|கணினி பூட்டப்பட்டது
        Going to sleep|கணினி தூங்கப் போகிறது
        Shutting down|கணினி அணைகிறது
        Restarting|கணினி மறுபடியும் தொடங்குகிறது
        Signing out|வெளியேறுகிறது
        This PC has no battery|இந்தக் கணினியில் பேட்டரி இல்லை
        Not connected to the internet|இன்டர்நெட் இணைப்பு இல்லை
        Connected over Wi-Fi|வைஃபை மூலம் இணைப்பு இருக்கிறது
        Connected by cable|கேபிள் மூலம் இணைப்பு இருக்கிறது
        Minimise the window|விண்டோவைச் சிறிதாக்கு
        Maximise the window|விண்டோவைப் பெரிதாக்கு
        Restore the window|விண்டோவைப் பழைய அளவுக்குக் கொண்டுவா
        Close the window|விண்டோவை மூடு
        Close the window?|இந்த விண்டோவை மூடட்டுமா?
        Window to the left half|விண்டோவை இடது பாதிக்கு நகர்த்து
        Window to the right half|விண்டோவை வலது பாதிக்கு நகர்த்து
        Show the desktop|டெஸ்க்டாப்பைக் காட்டு
        Take a screenshot|ஸ்க்ரீன்ஷாட் எடு
        Lock the PC|கணினியைப் பூட்டு
        Put the PC to sleep|கணினியைத் தூங்க வை
        Put the PC to sleep?|கணினியைத் தூங்க வைக்கட்டுமா?
        Shut down the PC|கணினியை அணை
        Shut down the PC?|கணினியை அணைக்கட்டுமா?
        Restart the PC|கணினியை மறுபடியும் தொடங்கு
        Restart the PC?|கணினியை மறுபடியும் தொடங்கட்டுமா?
        Sign out of Windows|விண்டோஸிலிருந்து வெளியேறு
        Sign out of Windows?|விண்டோஸிலிருந்து வெளியேறட்டுமா?
        Lock the display|டிஸ்ப்ளேவைப் பூட்டு
        Lock the keyboard and mouse|கீபோர்டையும் மவுஸையும் பூட்டு
        Lock the display, keyboard and mouse|டிஸ்ப்ளே, கீபோர்ட், மவுஸ் மூன்றையும் பூட்டு
        Unlock the display|டிஸ்ப்ளேவின் பூட்டைத் திற
        Unlock the keyboard and mouse|கீபோர்ட், மவுஸ் பூட்டைத் திற
        Unlock the display, keyboard and mouse|டிஸ்ப்ளே, கீபோர்ட், மவுஸ் பூட்டைத் திற
        The display is locked|டிஸ்ப்ளே பூட்டப்பட்டது
        Keyboard and mouse are locked|கீபோர்டும் மவுஸும் பூட்டப்பட்டன
        Display, keyboard and mouse are locked|டிஸ்ப்ளே, கீபோர்ட், மவுஸ் மூன்றும் பூட்டப்பட்டன
        Nothing is locked|எதுவும் பூட்டப்பட்டிருக்கவில்லை
        Connect a phone first. With keyboard and mouse locked only the phone could use this PC|முதலில் ஒரு போனை இணைக்கவும். கீபோர்டும் மவுஸும் பூட்டியிருக்கும்போது போன் மட்டுமே இந்தக் கணினியை இயக்க முடியும்
        Unlock it on your phone, or sign in to Windows here: press Ctrl+Alt+Del, choose “Lock”, and sign in|உங்கள் போனில் திறக்கவும். அல்லது இங்கே Ctrl+Alt+Del அழுத்தி, “Lock” தேர்ந்தெடுத்து, விண்டோஸில் உள்நுழையவும்
        Windows itself is locked on that PC. Nobody gets in there|அந்தக் கணினியில் விண்டோஸ் பூட்டப்பட்டிருக்கிறது. அங்கே யாரும் உள்ளே போக முடியாது
        Search the web|இணையத்தில் தேடு
        Scroll up|மேலே நகர்த்து
        Scroll down|கீழே நகர்த்து
        Scroll sideways|பக்கவாட்டில் நகர்த்து
        Move the pointer|மவுஸை நகர்த்து
        Click|கிளிக்
        Click?|கிளிக் செய்யட்டுமா?
        Double-click|டபுள் கிளிக்
        Right-click|ரைட் கிளிக்
        Middle-click|நடு கிளிக்
        Drag|இழு
        Let go of all keys|எல்லா கீகளையும் விடு
        Wait a moment|கொஞ்சம் காத்திரு
        Press a control|பட்டனை அழுத்து
        Go to a field|எழுதும் இடத்துக்குப் போ
        Copy a picture of the screen|திரையின் படத்தை காப்பி செய்
        Next step|அடுத்த படி
        Go ahead?|தொடரட்டுமா?
        Raptra cannot tell which field has the keyboard|எந்த இடத்தில் எழுதப்படும் என்று எனக்குத் தெரியவில்லை
        Another window was in the way|வேறு ஒரு விண்டோ குறுக்கே இருந்தது
        That is not the shared app|அது பகிரப்பட்ட ஆப் இல்லை
        The screen changed first|அதற்குள் திரை மாறிவிட்டது
        The screenshot was too old|திரையின் படம் பழையதாக இருந்தது
        No app to act in|வேலை செய்ய எந்த ஆப்பும் திறந்திருக்கவில்லை
        That control is greyed out|அந்த பட்டன் இப்போது இயங்காது
        No text field has the keyboard|எழுதும் இடம் எதுவும் தேர்வாகவில்லை
        That app is behind another window|அந்த ஆப் வேறு விண்டோவுக்குப் பின்னால் இருக்கிறது
        Password field: it asks you first|பாஸ்வேர்ட் இடம்: முதலில் உங்களைக் கேட்பேன்
        That app is not installed|அந்த ஆப் இந்தக் கணினியில் இல்லை
        Not a web address it may open|அந்த இணைய முகவரியைத் திறக்க முடியாது
        Windows did not open it|விண்டோஸ் அதைத் திறக்கவில்லை
        You did not allow it|நீங்கள் அனுமதிக்கவில்லை
        Stopped by you|நீங்கள் நிறுத்திவிட்டீர்கள்
        Stopped|நிறுத்தப்பட்டது
        You took over|நீங்களே கணினியைப் பயன்படுத்தியதால் நிறுத்திவிட்டேன்
        Paused. You took over|நீங்களே எடுத்துக்கொண்டதால் நிறுத்தினேன்
        That app runs as administrator|அந்த ஆப் அட்மினிஸ்ட்ரேட்டராக ஓடுகிறது
        You were holding a key|நீங்கள் ஒரு கீயை அழுத்திக்கொண்டிருந்தீர்கள்
        It did not work|அது வேலை செய்யவில்லை
        That did not work|அது வேலை செய்யவில்லை
        No window is open in front|முன்னால் எந்த விண்டோவும் திறந்திருக்கவில்லை
        The volume did not change|ஒலி அளவு மாறவில்லை
        The sound did not change|ஒலி மாறவில்லை
        Windows did not allow it|விண்டோஸ் அனுமதிக்கவில்லை
        Nothing is waiting for your answer|உங்கள் பதிலுக்காக எதுவும் காத்திருக்கவில்லை
        That question ran out. Please ask again|கேள்விக்கான நேரம் முடிந்தது. மறுபடியும் கேளுங்கள்
        Click Allow or press the key for this|இதற்கு Allow பட்டனை அழுத்துங்கள்
        Nothing is running|இப்போது எந்த வேலையும் நடக்கவில்லை
        Still at it|இன்னும் வேலை நடக்கிறது
        It has a question for you|உங்களிடம் ஒரு கேள்வி இருக்கிறது
        Starting the brain|தயாராகிறது
        The brain is not ready yet|இன்னும் தயாராகவில்லை
        The brain on the PC is not running yet|கணினியில் Raptra இன்னும் தயாராகவில்லை
        Back online|மறுபடியும் இணைந்தது
        I could not hear that|சரியாகக் கேட்கவில்லை
        I could not hear that. Try again|சரியாகக் கேட்கவில்லை. மறுபடியும் சொல்லுங்கள்
        Is this right? Press Enter to send|இது சரியா? அனுப்ப Enter அழுத்துங்கள்
        Say yes, no or do it now|ஆமா, வேண்டாம் அல்லது இப்பவே பண்ணு என்று சொல்லுங்கள்
        Add a key in Settings > Models|Settings > Models பகுதியில் கீ சேர்க்கவும்
        Pick an app in Settings > Privacy|Settings > Privacy பகுதியில் ஒரு ஆப்பைத் தேர்ந்தெடுங்கள்
        Planned. Nothing was clicked|திட்டம் மட்டும். எதுவும் கிளிக் செய்யப்படவில்லை
        The microphone did not open|மைக்ரோஃபோன் திறக்கவில்லை
        The PC is locked. Unlock it first: nobody can click on a locked screen, not even Raptra|கணினி பூட்டப்பட்டிருக்கிறது. முதலில் அதைத் திறங்கள்: பூட்டிய திரையில் Raptra-ஆலும் கிளிக் செய்ய முடியாது
        The PC is locked. Unlock it first: nothing can be opened on a locked screen|கணினி பூட்டப்பட்டிருக்கிறது. முதலில் அதைத் திறங்கள்: பூட்டிய திரையில் எதையும் திறக்க முடியாது
        Raptra asks something. Answer that first|Raptra ஒரு கேள்வி கேட்கிறது. முதலில் அதற்குப் பதில் சொல்லுங்கள்
        Raptra is still working. Tap Stop first, or wait until it is done|Raptra இன்னும் வேலை செய்கிறது. முதலில் Stop அழுத்துங்கள், அல்லது முடியும் வரை காத்திருங்கள்
        That app is not on the PC any more. Take it off your shortcuts|அந்த ஆப் இப்போது கணினியில் இல்லை. அதை ஷார்ட்கட்டிலிருந்து எடுத்துவிடுங்கள்
        That did not reach the Live model, because the conversation is over. Please send it again|உரையாடல் முடிந்துவிட்டதால் அது Live-க்குப் போகவில்லை. மறுபடியும் அனுப்புங்கள்
        Raptra is a Coach on the PC: it only shows, and opens nothing. Switch to Strike or Shadow there|கணினியில் Raptra, Coach முறையில் இருக்கிறது: அது காட்டும், எதையும் திறக்காது. அங்கே Strike அல்லது Shadow-க்கு மாற்றுங்கள்
        Raptra is in Private mode on the PC and works in one app only|கணினியில் Raptra, Private முறையில் இருக்கிறது. ஒரே ஒரு ஆப்பில் மட்டும் வேலை செய்யும்
        Raptra only plans on the PC and opens nothing. Switch to Strike or Shadow there|கணினியில் Raptra திட்டம் மட்டும் போடுகிறது, எதையும் திறக்காது. அங்கே Strike அல்லது Shadow-க்கு மாற்றுங்கள்
        Windows did not say which apps there are. Please try again|எந்த ஆப்கள் இருக்கின்றன என்று Windows சொல்லவில்லை. மறுபடியும் முயற்சி செய்யுங்கள்
        The PC is locked|கணினி பூட்டப்பட்டிருக்கிறது
        Raptra is a Coach on the PC: it only shows, and never clicks. Switch to Strike or Shadow there|கணினியில் Raptra, Coach முறையில் இருக்கிறது: அது காட்டும், கிளிக் செய்யாது. அங்கே Strike அல்லது Shadow-க்கு மாற்றுங்கள்
        Showing the screen is switched off on the PC, in Settings > Phone|திரையைக் காட்டுவது கணினியில் Settings > Phone பகுதியில் நிறுத்தப்பட்டிருக்கிறது
        There is no unfinished task|பாதியில் நின்ற வேலை எதுவும் இல்லை
        Memory is off|நினைவகம் நிறுத்தப்பட்டிருக்கிறது
        Memory is off, so I cannot keep that. You can turn it on in Settings > Memory|நினைவகம் நிறுத்தப்பட்டிருப்பதால் அதை வைத்துக்கொள்ள முடியாது. Settings > Memory பகுதியில் அதை இயக்கலாம்
        I do not keep passwords, codes or keys|பாஸ்வேர்ட், கோட், கீ ஆகியவற்றை நான் வைத்துக்கொள்வதில்லை
        I will remember that|அதை நினைவில் வைத்துக்கொள்கிறேன்
        Nothing yet. Say “remember that …” and I will keep it|இன்னும் எதுவும் இல்லை. “… ஞாபகம் வை” என்று சொன்னால் வைத்துக்கொள்கிறேன்
        This is what I remember:|எனக்கு நினைவில் இருப்பவை:
        I remember nothing about that|அதைப் பற்றி எனக்கு எதுவும் நினைவில் இல்லை
        Forgotten|மறந்துவிட்டேன்
        Everything is forgotten|எல்லாவற்றையும் மறந்துவிட்டேன்
        Forget everything I remember?|நினைவில் உள்ள எல்லாவற்றையும் மறந்துவிடட்டுமா?
        Forget this?|இதை மறந்துவிடட்டுமா?
        Nothing was forgotten|எதையும் மறக்கவில்லை
        Nothing|எதுவும் இல்லை
        This cannot be undone|இதைத் திரும்பப் பெற முடியாது
        The model refused the key|மாடல் அந்த கீயை ஏற்கவில்லை
        Re-enter the key in Settings > Models|Settings > Models பகுதியில் கீயை மறுபடியும் சேர்க்கவும்
        The model is busy or out of quota|மாடல் பிஸியாக இருக்கிறது, அல்லது அதன் அளவு முடிந்துவிட்டது
        Wait a minute or pick another model|ஒரு நிமிடம் காத்திருங்கள், அல்லது வேறு மாடலைத் தேர்ந்தெடுங்கள்
        The model took too long|மாடல் அதிக நேரம் எடுத்துக்கொண்டது
        Try again, or pick a faster model|மறுபடியும் முயற்சி செய்யுங்கள், அல்லது வேகமான மாடலைத் தேர்ந்தெடுங்கள்
        Could not reach the model|மாடலை அடைய முடியவில்லை
        Check your connection, then try again|இன்டர்நெட் இணைப்பைப் பார்த்துவிட்டு மறுபடியும் முயற்சி செய்யுங்கள்
        That account is out of credit|அந்தக் கணக்கில் பணம் தீர்ந்துவிட்டது
        The account behind this model is out of credit|இந்த மாடலின் கணக்கில் பணம் தீர்ந்துவிட்டது
        Add credit on the company's website, or pick another model in Settings > Models|அந்த நிறுவனத்தின் இணையதளத்தில் பணம் சேர்க்கவும், அல்லது Settings > Models பகுதியில் வேறு மாடலைத் தேர்ந்தெடுங்கள்
        Took too long, so I stopped|அதிக நேரம் ஆனதால் நிறுத்திவிட்டேன்
        Stuck on the same step, so I stopped|ஒரே இடத்தில் சிக்கியதால் நிறுத்திவிட்டேன்
        Typed the same text again, so I stopped|அதே எழுத்து மறுபடியும் வந்ததால் நிறுத்திவிட்டேன்
        Ran out of steps before finishing|வேலை முடிவதற்குள் படிகள் தீர்ந்துவிட்டன
        Done, but I could not confirm it|முடிந்தது, ஆனால் என்னால் உறுதி செய்ய முடியவில்லை
        The model is busy. Trying again shortly|மாடல் பிஸியாக இருக்கிறது. சற்று நேரத்தில் மறுபடியும் முயற்சிக்கிறேன்
        That did not work. Looking for another way|அது வேலை செய்யவில்லை. வேறு வழி பார்க்கிறேன்
        Checking the result|முடிவைச் சரிபார்க்கிறேன்
        There is nothing to save yet. Do it once, then say it again|சேமிக்க இன்னும் எதுவும் இல்லை. ஒரு முறை செய்துவிட்டு மறுபடியும் சொல்லுங்கள்
        Your phone sees this screen|உங்கள் ஃபோன் இந்தத் திரையைப் பார்க்கிறது
        that app did not answer|அந்த ஆப் பதில் சொல்லவில்லை
        """.Split('\n').Select(l => l.Trim().Split('|')).ToDictionary(p => p[0], p => p[1]);

    /// With something of the user's own in them: a name, a number.
    static readonly (Regex Rx, string To)[] Patterns = """
        Row (\d+) of (\d+)|$2-ல் $1-வது வரிசை
        Done for (\d+) rows|$1 வரிசைகளும் முடிந்தன
        (\d+) of (\d+) rows? done, then it was stopped|$2 வரிசைகளில் $1 முடிந்தது, பிறகு நிறுத்தப்பட்டது
        (\d+) of (\d+) rows? done\. Row (\d+) of the table did not work: (.+)|$2 வரிசைகளில் $1 முடிந்தது. டேபிளின் $3-வது வரிசை சரியாக வரவில்லை: $4
        a name can have up to (\d+) letters|பெயரில் $1 எழுத்துகள் வரை இருக்கலாம்
        there is already a workflow called “(.+)”\. Pick another name|“$1” என்ற பெயரில் ஏற்கனவே ஒரு ஒர்க்ஃப்ளோ இருக்கிறது. வேறு பெயர் கொடுங்கள்
        Kept\. Say “run (.+?)”, or .+|சேமித்துவிட்டேன். “run $1” என்று சொல்லுங்கள்
        Learned: (\d+) steps?\. Say .+|கற்றுக்கொண்டேன்: $1 படிகள். “மறுபடியும் பண்ணு” அல்லது “Contacts-ல ஒவ்வொரு வரிசைக்கும் இதை பண்ணு” என்று சொல்லுங்கள்
        Watching: (\d+) steps?\. Say “done”|கவனிக்கிறேன்: $1 படிகள். “முடிஞ்சுது” என்று சொல்லுங்கள்
        I found no table called “(.+)” in your folders\. It has to be an Excel or a CSV file|உங்கள் ஃபோல்டர்களில் “$1” என்ற டேபிள் இல்லை. அது Excel அல்லது CSV ஃபைலாக இருக்க வேண்டும்
        There are (\d+) tables like that: (.+)\. Select the right one in the file manager and say “do it for every row”|அப்படி $1 டேபிள்கள் இருக்கின்றன: $2. ஃபைல் மேனேஜரில் சரியானதைத் தேர்ந்தெடுத்து “do it for every row” என்று சொல்லுங்கள்
        Nothing of what you showed me is in “(.+)”\. Show it with one of its rows, .+|நீங்கள் காட்டியது எதுவும் “$1”-ல் இல்லை. அதிலுள்ள ஒரு வரிசையை வைத்துக் காட்டுங்கள், எந்த மதிப்பு எங்கே என்று புரிந்துகொள்வேன்
        There is no other row in “(.+)”|“$1”-ல் வேறு வரிசை இல்லை
        Do it for 1 row of “(.+)”\?|“$1”-ன் 1 வரிசைக்குச் செய்யட்டுமா?
        Do it for (\d+) rows of “(.+)”\?|“$2”-ன் $1 வரிசைகளுக்குச் செய்யட்டுமா?
        Do it for (\d+) rows? of “(.+)”|“$2”-ன் $1 வரிசைகளுக்குச் செய்
        For each: (.+)\. (\d+) rows? (?:is|are) left out: something is missing in them|ஒவ்வொன்றுக்கும்: $1. $2 வரிசைகள் விடப்படும்: அவற்றில் ஏதோ விடுபட்டிருக்கிறது
        For each: (.+?)\. Raptra asks only this once, also before: (.+)|ஒவ்வொன்றுக்கும்: $1. இப்போது ஒரு தடவை மட்டும் கேட்கிறேன், இதற்கும் சேர்த்து: $2
        For each: (.+)|ஒவ்வொன்றுக்கும்: $1
        Write into (.+)|$1-ல் எழுது
        (\d+) numbers\. Say or type one, such as “(\d+)”|$1 எண்கள். ஒன்றைச் சொல்லுங்கள் அல்லது எழுதுங்கள், உதாரணமாக “$2”
        (?:Click|Double-click|Right-click) number (\d+)|எண் $1-ஐ அழுத்து
        Let the pack read (\d+) files?\?|குழு $1 ஃபைல்களைப் படிக்கட்டுமா?
        Let the pack read (\d+) files?|குழு $1 ஃபைல்களைப் படிக்கட்டும்
        The pack is out: (\d+) files? in “(.+)”, a helper for each\. I tell you when it is back|குழு கிளம்பிவிட்டது: “$2”-ல் $1 ஃபைல்கள், ஒவ்வொன்றுக்கும் ஒரு உதவியாளர். முடிந்ததும் சொல்கிறேன்
        The pack read (\d+) of (\d+) files|குழு $2 ஃபைல்களில் $1 படித்துவிட்டது
        In “(.+)”\. What is in them goes to (.+), one question for each file or a few more|“$1”-ல். அவற்றில் இருப்பது $2-க்குப் போகும், ஒவ்வொரு ஃபைலுக்கும் ஒன்று அல்லது சில கேள்விகள்
        there are (\d+) folders called “(.+?)”: (.+)\. Say which one, such as “(.+)”|“$2” என்ற பெயரில் $1 ஃபோல்டர்கள் இருக்கின்றன: $3. எது என்று சொல்லுங்கள், உதாரணமாக “$4”
        there are more than (\d+) files in “(.+)”\. Choose a folder with fewer|“$2”-ல் $1 ஃபைல்களுக்கு மேல் இருக்கின்றன. குறைவாக உள்ள ஃபோல்டரைத் தேர்ந்தெடுக்கவும்
        there is nothing in “(.+?)” that the pack can read(.*)|“$1”-ல் குழு படிக்கக்கூடிய எதுவும் இல்லை
        Volume (\d+) ?%|ஒலி அளவு $1%
        Brightness (\d+) ?%|வெளிச்சம் $1%
        Battery (\d+)%, plugged in|பேட்டரி $1%, சார்ஜ் ஆகிறது
        Battery (\d+)%, full|பேட்டரி $1%, முழுமையாக இருக்கிறது
        Battery (\d+)%, about (\d+) h (\d+) min left|பேட்டரி $1%, சுமார் $2 மணி $3 நிமிடம் வரும்
        Battery (\d+)%, about (\d+) min left|பேட்டரி $1%, சுமார் $2 நிமிடம் வரும்
        Battery (\d+)%|பேட்டரி $1%
        It is (\d.*)|இப்போது நேரம் $1
        (.+) minimised|$1 சிறிதாக்கப்பட்டது
        (.+) maximised|$1 பெரிதாக்கப்பட்டது
        (.+) restored|$1 பழைய அளவுக்கு வந்தது
        (.+) closed|$1 மூடப்பட்டது
        (.+) on the left|$1 இடது பக்கம் வந்தது
        (.+) on the right|$1 வலது பக்கம் வந்தது
        (.+) was asked to close and is still open. It may be asking about unsaved work|$1 இன்னும் மூடவில்லை. சேமிக்காத வேலை பற்றி அது கேட்கலாம்
        (.+) did not react. Windows does not let Raptra move apps that run as administrator|$1 பதில் தரவில்லை. அட்மினிஸ்ட்ரேட்டராக ஓடும் ஆப்களை நகர்த்த விண்டோஸ் விடுவதில்லை
        (.+) was started\. No window came to the front yet|$1 தொடங்கிவிட்டேன். இன்னும் எந்த விண்டோவும் முன்னால் வரவில்லை
        (.+) is open|$1 திறந்திருக்கிறது
        (.+) is not open|$1 திறந்திருக்கவில்லை
        Saved as (\S+\.png) in Pictures > Screenshots|Pictures > Screenshots-ல் $1 என்று சேமித்துவிட்டேன்
        Open (.+) settings|$1 அமைப்புகளைத் திற
        (.+) settings|$1 அமைப்புகள் திறந்தது
        Open (.+)\?|$1 திறக்கட்டுமா?
        Open (.+)|$1 திற
        Opened (.+)|$1 திறந்துவிட்டேன்
        Close (.+)\?|$1 மூடட்டுமா?
        Close (.+)|$1 மூடு
        Clicked “(.+)”|“$1” கிளிக் செய்துவிட்டேன்
        Click “(.+)”|“$1” கிளிக் செய்
        Press “(.+)”\?|“$1” அழுத்தட்டுமா?
        Right-click “(.+)”\?|“$1” மீது ரைட் கிளிக் செய்யட்டுமா?
        Type “(.*)”\?|“$1” என்று எழுதட்டுமா?
        Type “(.*)” on “(.+)”\?|“$2”-ல் “$1” என்று எழுதட்டுமா?
        Type (\d+) characters?|$1 எழுத்துகளை எழுது
        Typed (\d+) characters?|$1 எழுத்துகளை எழுதிவிட்டேன்
        Press (\S.{0,30})\?|$1 அழுத்தட்டுமா?
        Pressed (\S.{0,30})|$1 அழுத்திவிட்டேன்
        Press (\S.{0,30})|$1 அழுத்து
        Hold (\S.{0,30})|$1 அழுத்திப் பிடி
        Let go of (\S.{0,30})|$1 விடு
        There is no single “(.+)” to click|கிளிக் செய்ய “$1” என்று ஒன்று மட்டும் இல்லை
        Planned: (.+)|திட்டம்: $1
        I will remember: (.+)|நினைவில் வைத்துக்கொள்கிறேன்: $1
        Forget these (\d+) things\?|இந்த $1 விஷயங்களை மறந்துவிடட்டுமா?
        (\d+) things. This cannot be undone|$1 விஷயங்கள். இதைத் திரும்பப் பெற முடியாது
        Saved. Say “run (.+)”|சேமித்துவிட்டேன். “$1 ரன் பண்ணு” என்று சொல்லுங்கள்
        Asked: (.+)|கேட்டது: $1
        This took longer than (\d+) minutes, so I paused|$1 நிமிடங்களுக்கு மேல் ஆனதால் நிறுத்தி வைத்திருக்கிறேன்
        It still did not work after (\d+) other tries|வேறு $1 வழிகளில் முயன்றும் வேலை செய்யவில்லை
        Windows has no (.+) voice yet. See Settings > Voice|விண்டோஸில் இன்னும் தமிழ்க் குரல் இல்லை. Settings > Voice பாருங்கள்
        Missed at (.+)|$1 மணிக்கு நடக்கவில்லை
        Set a timer for (.+)|டைமர் வை: $1
        Timer set: (.+)|டைமர் வைத்துவிட்டேன்: $1
        Alarm set for (.+)|அலாரம் வைத்துவிட்டேன்: $1
        The battery is at (\d+) percent|பேட்டரி $1 சதவீதம்
        The download is finished: (.+)|டவுன்லோட் முடிந்தது: $1
        I keep watch: (.+)\. Then I do this: (.+)|கவனிக்கிறேன்: $1. பிறகு இதைச் செய்வேன்: $2
        I keep watch: (.+)\. I will tell you here and on your phone|கவனிக்கிறேன்: $1. இங்கேயும் உங்கள் ஃபோனிலும் சொல்கிறேன்
        I keep watch: (.+)\. I will tell you here|கவனிக்கிறேன்: $1. இங்கே சொல்கிறேன்
        Now I do this: (.+)|இப்போது இதைச் செய்கிறேன்: $1
        I kept watch until now, and it has not happened: (.+)|இதுவரை கவனித்தேன், இன்னும் நடக்கவில்லை: $1
        This will not happen any more: (.+)|இது இனி நடக்காது: $1
        I cannot keep watch any longer\. (.+)|இனி என்னால் கவனிக்க முடியாது. $1
        No longer keeping watch for (\d+) things|$1 விஷயங்களைக் கவனிப்பதை நிறுத்திவிட்டேன்
        No longer keeping watch: (.+)|கவனிப்பதை நிறுத்திவிட்டேன்: $1
        I already keep watch for (\d+) things\. Say .+|ஏற்கெனவே $1 விஷயங்களைக் கவனிக்கிறேன். முதலில் ஒன்றை நிறுத்தச் சொல்லுங்கள்
        Send what is selected to the phone|தேர்ந்தெடுத்ததை ஃபோனுக்கு அனுப்பு
        Send a picture of the screen to the phone|திரையின் படத்தை ஃபோனுக்கு அனுப்பு
        Send what you copied to the phone|காப்பி செய்ததை ஃபோனுக்கு அனுப்பு
        Send the newest download to the phone|கடைசி டவுன்லோடை ஃபோனுக்கு அனுப்பு
        Send (.+) to the phone|$1 ஃபோனுக்கு அனுப்பு
        (.+) (?:go|goes) to your phone now|$1 இப்போது உங்கள் ஃபோனுக்கு வருகிறது
        (.+) will be on your phone as soon as you open Raptra there|ஃபோனில் Raptra-வைத் திறந்ததும் $1 அங்கே வந்துவிடும்
        There are (\S+) files like that: (.+)\. Say the whole name, or say “the newest”|அப்படி பல ஃபைல்கள் இருக்கின்றன: $2. முழுப் பெயரைச் சொல்லுங்கள், அல்லது “the newest” என்று சொல்லுங்கள்
        (.+) is on the clipboard\. Press \S+ where it belongs|$1 காப்பி ஆகிவிட்டது. வேண்டிய இடத்தில் ஒட்டவும்
        (.+) went to the printer|$1 பிரிண்டருக்குப் போய்விட்டது
        (.+) is in Downloads, in the folder Raptra|$1 Downloads-இல் Raptra ஃபோல்டரில் இருக்கிறது
        I will remind you ([^:]+(?::\d\d)?(?: [ap]m| [AP]M)?): (.+)|$1 ஞாபகப்படுத்துகிறேன்: $2
        Reminder: (.+)|ஞாபகம்: $1
        Again in (.+)|$1 கழித்து மறுபடியும்
        It is (\d.*)|மணி $1
        Timer: (.+) (?:is|are) over|டைமர்: $1 முடிந்தது
        ([^:]+): (.+) (?:is|are) over|$1: $2 முடிந்தது
        There is no (?:\S+ )?(?:timer|alarm|reminder)|அப்படி எதுவும் இல்லை
        There are (\d+)\. Say .+|$1 இருக்கின்றன. எது என்று சொல்லுங்கள்
        Cancelled: (\d+) (?:timers|alarms|reminders)|$1 ரத்து செய்யப்பட்டன
        Cancelled: (.+)|ரத்து செய்யப்பட்டது: $1
        Missed (.+)|தவறவிட்டது: $1
        (.+) left|இன்னும் $1
        ((?:today|tomorrow|on \S+(?: \S+)?) at .+)|$1
        """.Split('\n').Select(l => l.Trim()).Select(l => (l, i: l.LastIndexOf('|'))).Select(x => (new Regex($"^{x.l[..x.i]}$", RegexOptions.CultureInvariant), x.l[(x.i + 1)..])).ToArray();

    /// The lengths and days inside such a sentence.
    static string Lasting(string t)
    {
        foreach (var (en, ta) in new[] { (@"(\d+) hours?\b", "$1 மணி நேரம்"), (@"(\d+) minutes?\b", "$1 நிமிடம்"), (@"(\d+) seconds?\b", "$1 விநாடி"), (@"\btoday at (\S+(?: [AP]M)?)", "இன்று $1 மணிக்கு"), (@"\btomorrow at (\S+(?: [AP]M)?)", "நாளை $1 மணிக்கு") }) t = Regex.Replace(t, en, ta, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        return t;
    }

    static string? InTamil(string t)
    {
        if (Tamils.TryGetValue(t, out var known)) return known;
        // Written with a small letter inside another sentence, or with a full stop.
        if (t.Length > 0 && char.IsLower(t[0]) && Tamils.TryGetValue(char.ToUpperInvariant(t[0]) + t[1..], out known)) return known;
        if (t.StartsWith("Today is ") && DateTime.TryParseExact(t[9..], "dddd d MMMM yyyy", CultureInfo.GetCultureInfo("en-GB"), DateTimeStyles.None, out var d))
            return $"இன்று {d.ToString("dddd, d MMMM yyyy", CultureInfo.GetCultureInfo("ta-IN"))}";
        if (t.Contains('\n') && t.Split('\n') is var lines && lines.Select(InTamil).ToArray() is var each && each.All(x => x is not null)) return string.Join("\n", each);
        foreach (var (rx, to) in Patterns) if (rx.Match(t) is { Success: true } m) return Lasting(m.Result(to));
        return null;
    }
}
