param($dir) Add-Type -AssemblyName System.Speech; $f=New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo 24000,'Sixteen','Mono'
$e=New-Object System.Speech.Recognition.SpeechRecognitionEngine ([Globalization.CultureInfo]'en-US'); foreach($n in 'AdaptationOn','PersistedBackgroundAdaptation'){ "$n at first: $($e.QueryRecognizerSetting($n))" }; $e.Dispose()
$all=@{do_it_now='do it now';long='summarise this page for me and write it down';click_save='click save';elephant='click the purple elephant'}
foreach($k in $all.Keys){ $s=New-Object System.Speech.Synthesis.SpeechSynthesizer; $m=New-Object IO.MemoryStream; $s.SetOutputToAudioStream($m,$f); $s.Speak($all[$k]); $s.SetOutputToNull(); [IO.File]::WriteAllBytes("$dir\$k.pcm",$m.ToArray()); $s.Dispose() }
