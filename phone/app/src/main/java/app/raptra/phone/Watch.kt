package app.raptra.phone

import android.Manifest
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.content.pm.ServiceInfo
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.PowerManager
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat

/**
 * While the PC works on something the phone stays in touch, also in the pocket: Android shows a notification for that, and
 * a question of Raptra can be answered right there. When the task is over, so is this.
 */
class Watch : Service() {
    private var awake: PowerManager.WakeLock? = null

    override fun onBind(i: Intent?): IBinder? = null

    override fun onStartCommand(i: Intent?, flags: Int, id: Int): Int {
        val app = application as App
        try { ServiceCompat.startForeground(this, RUNS, running(app), ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE) } catch (_: IllegalStateException) { stopSelf(); return START_NOT_STICKY }
        me = this
        if (awake == null) awake = getSystemService(PowerManager::class.java).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "raptra:task").apply { acquire(2 * 60 * 60 * 1000L) }
        look(app)
        return START_NOT_STICKY
    }

    override fun onDestroy() {
        me = null
        on = false
        awake?.let { if (it.isHeld) it.release() }
        super.onDestroy()
    }

    companion object {
        private const val RUNS = 1
        private const val ASKS = 2
        private const val ENDED = 3
        private const val CAME = 4
        private var me: Watch? = null
        private val main = Handler(Looper.getMainLooper())
        private var asked = ""
        private var worked = false
        private var began = 0L
        private var quietSince = 0L
        var on = false
            private set

        fun channels(c: Context) = c.getSystemService(NotificationManager::class.java).createNotificationChannels(listOf(
            NotificationChannel("runs", "While the PC works", NotificationManager.IMPORTANCE_LOW),
            NotificationChannel("asks", "Questions and results", NotificationManager.IMPORTANCE_HIGH),
        ))

        /** Something was asked for. The app is on the screen at that moment, so Android allows this. */
        fun begin(app: App) {
            worked = false
            began = now()
            quietSince = 0
            on = true
            // Asked by name with the app closed, Android does not always allow a second service. The one that listens for the name keeps the app awake as well.
            try { ContextCompat.startForegroundService(app, Intent(app, Watch::class.java)) } catch (_: IllegalStateException) { on = Calls.up; if (on) look(app) }
        }
        fun end(app: App) { on = false; app.stopService(Intent(app, Watch::class.java)); asked = ""; NotificationManagerCompat.from(app).run { cancel(ASKS); if (me == null) cancel(RUNS) } }
        /** The user looks at the app: what the notifications say is on the screen. */
        fun seen(app: App) = NotificationManagerCompat.from(app).run { cancel(ASKS); cancel(ENDED); cancel(CAME) }

        /** A question during a Live conversation, or null when it is answered. */
        fun asked(app: App, q: kotlinx.serialization.json.JsonObject?) {
            if (on) return // then it shows them itself
            if (q == null) NotificationManagerCompat.from(app).cancel(ASKS) else if (!app.visible) show(app, ASKS, question(app, q.text("id"), q.text("ask"), q.text("why")))
        }

        /** A file from the PC, while nobody looks. */
        fun came(app: App, name: String) { if (!app.visible) show(app, CAME, base(app, "asks").setAutoCancel(true).setContentTitle("From ${app.pc?.name ?: "the PC"}").setContentText(name).build()) }

        private fun now() = android.os.SystemClock.elapsedRealtime()
        private var mine: App? = null
        private val again = Runnable { mine?.let { look(it) } }

        /** The PC said something, or it went silent. */
        fun look(app: App) {
            if (!on) return
            mine = app
            val s = app.state
            val q = s?.part("question")
            val busy = s?.on("busy") == true || q != null
            if (busy) worked = true
            show(app, RUNS, running(app))
            if (q == null) { if (asked.isNotEmpty()) { asked = ""; NotificationManagerCompat.from(app).cancel(ASKS) } }
            else if (q.text("id") != asked) { asked = q.text("id"); if (!app.visible) show(app, ASKS, question(app, q.text("id"), q.text("ask"), q.text("why"))) }
            // A short command is over before the first look. And a PC that is gone for ten minutes does not come back for this.
            val over = !busy && app.sending == null && !app.luggage.busy && app.line == Link.Line.Here && (worked || now() - began > 4000)
            val gone = app.line != Link.Line.Here
            if (over || gone) { if (quietSince == 0L) quietSince = now() } else quietSince = 0
            main.removeCallbacks(again)
            if (quietSince > 0 && now() - quietSince > (if (gone) 600_000 else 1500) && !Talk.speaking) {
                if (gone) Talk.lost(app, "The PC is no longer there.")
                if (!app.visible) { show(app, ENDED, result(app, gone)) }
                end(app)
                if (!app.visible && !app.agent.on) app.close()
            } else main.postDelayed(again, 1000)
        }

        private fun open(app: App) = PendingIntent.getActivity(app, 0, Intent(app, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE)
        fun base(app: App, channel: String) = NotificationCompat.Builder(app, channel).setSmallIcon(R.drawable.bird).setColor(0xFF6A9700.toInt()).setContentIntent(open(app))
            .setVisibility(NotificationCompat.VISIBILITY_PRIVATE)

        private fun running(app: App): Notification {
            val s = app.state
            val pc = app.pc?.name ?: "your PC"
            return base(app, "runs").setOngoing(true).setSilent(true).setContentTitle(if (app.line != Link.Line.Here) "Looking for $pc" else if (app.luggage.bundle != null) "Sending files to $pc" else "Raptra works on $pc")
                .setContentText(app.luggage.bundle?.text?.ifEmpty { null } ?: s?.part("task")?.text("title") ?: s?.text("line"))
                .addAction(0, "Stop", answer(app, "stop", "", false, 9)).build()
        }
        private fun question(app: App, id: String, ask: String, why: String) = base(app, "asks").setContentTitle("Raptra asks").setContentText(ask).setStyle(NotificationCompat.BigTextStyle().bigText(if (why.isEmpty()) ask else "$ask\n$why"))
            .setCategory(NotificationCompat.CATEGORY_CALL).setPriority(NotificationCompat.PRIORITY_HIGH).setTimeoutAfter(60_000)
            .addAction(0, "Do it now", answer(app, "answer", id, true, 1)).addAction(0, "No", answer(app, "answer", id, false, 2)).build()
        private fun result(app: App, gone: Boolean): Notification {
            val s = app.state
            val t = s?.part("task")
            val asks = s?.text("asks").orEmpty()
            val title = when { gone -> "${app.pc?.name ?: "The PC"} is no longer there"; asks.isNotEmpty() -> "Raptra has a question"; else -> Tongue.say(if (t?.on("landed") == true) "Done." else "That did not work.", s?.text("lang").orEmpty()).trimEnd('.', '।') }
            val text = if (gone) t?.text("title").orEmpty() else asks.ifEmpty { s?.text("answer").orEmpty() }.ifEmpty { t?.text("problem").orEmpty() }.ifEmpty { t?.text("title").orEmpty() }
            return base(app, "asks").setAutoCancel(true).setSilent(Hey.called) /* it was said already, and the phone listens on */.setContentTitle(title).setContentText(text).setStyle(NotificationCompat.BigTextStyle().bigText(text.take(600))).build()
        }
        private fun answer(app: App, what: String, id: String, yes: Boolean, n: Int): PendingIntent =
            PendingIntent.getBroadcast(app, n, Intent(app, Answer::class.java).setAction(what).putExtra("q", id).putExtra("yes", yes), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)

        private fun show(app: App, id: Int, n: Notification) {
            if (android.os.Build.VERSION.SDK_INT < 33 || ContextCompat.checkSelfPermission(app, Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED) NotificationManagerCompat.from(app).notify(id, n)
        }
    }
}

/** A button in a notification. */
class Answer : BroadcastReceiver() {
    override fun onReceive(c: Context, i: Intent) {
        val app = c.applicationContext as App
        if (i.action == "stop") app.stop() else app.answer(i.getStringExtra("q").orEmpty(), i.getBooleanExtra("yes", false))
        NotificationManagerCompat.from(c).cancel(2)
    }
}
