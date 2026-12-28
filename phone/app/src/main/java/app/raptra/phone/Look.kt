package app.raptra.phone

import androidx.annotation.DrawableRes
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Icon
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Outline
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.PathFillType
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.scale
import androidx.compose.ui.graphics.drawscope.translate
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.graphics.vector.PathParser
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.DeviceFontFamilyName
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Density
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlin.math.PI
import kotlin.math.max
import kotlin.math.min
import kotlin.math.pow
import kotlin.math.sin

/** The colours of Raptra on the PC. `fill` is what a button is made of, `pulse` thin lines and marks. */
class Paint(val dark: Boolean, val ink: Color, val ink2: Color, val surface: Color, val sunken: Color, val raised: Color, val chosen: Color, val edge: Color, val fill: Color, val onFill: Color, val pulse: Color, val accentText: Color, val cool: Color, val muse: Color, val wait: Color, val good: Color, val bad: Color)

val Volt = Color(0xFFC8FF2E)
val Light = Paint(false, Color(0xFF0A0C0F), Color(0xFF474E48), Color(0xFFF3F5EE), Color(0xFFE8EBE1), Color(0xFFFDFEFA), Color(0xFFFDFEFA), Color(0x260A0C0F), Color(0xFF12161A), Volt, Color(0xFF6A9700), Color(0xFF4D6B00), Color(0xFF0B6FA8), Color(0xFF6A3FE0), Color(0xFF8A5A00), Color(0xFF0B7A4E), Color(0xFFC4263A))
val Dark = Paint(true, Color(0xFFF2F5EC), Color(0xFFA7AEA4), Color(0xFF0E1114), Color(0xFF15191D), Color(0xFF1D2227), Color(0xFF20270F), Color(0x26F2F5EC), Volt, Color(0xFF0A0C0F), Volt, Volt, Color(0xFF4FD8FF), Color(0xFFA98BFF), Color(0xFFFFC233), Color(0xFF3EF0A0), Color(0xFFFF6B78))
val LocalPaint = staticCompositionLocalOf { Light }

/** For names and titles: narrow and strong. It is on every Android, so nothing has to be packed for it. */
val Narrow = DeviceFontFamilyName("sans-serif-condensed").let { FontFamily(Font(it, FontWeight.Normal), Font(it, FontWeight.Medium), Font(it, FontWeight.Bold)) }

/** Two opposite corners are cut off: top right and bottom left. */
class Cut(private val corner: Dp) : Shape {
    override fun createOutline(size: Size, layoutDirection: LayoutDirection, density: Density): Outline {
        val c = min(with(density) { corner.toPx() }, min(size.width, size.height) / 2)
        return Outline.Generic(Path().apply { moveTo(0f, 0f); lineTo(size.width - c, 0f); lineTo(size.width, c); lineTo(size.width, size.height); lineTo(c, size.height); lineTo(0f, size.height - c); close() })
    }
}
val Small = Cut(8.dp)
val Medium = Cut(12.dp)
val Large = Cut(16.dp)

// The raptor

/** What the eyes of the raptor say. */
enum class Mood { Ready, Listening, Thinking, Working, Waiting, Trouble, Done }
fun eye(m: Mood) = when (m) { Mood.Listening -> Color(0xFF4FD8FF); Mood.Thinking -> Color(0xFFA98BFF); Mood.Waiting -> Color(0xFFFFC233); Mood.Trouble -> Color(0xFFFF4D5E); Mood.Done -> Color(0xFF3EF0A0); else -> Volt }

private fun path(d: String) = PathParser().parsePathString(d).toPath()
private object Bird {
    val wing = path("M0 15 L30 22 L45 35 L50 32.5 L55 35 L70 22 L100 15 L88 36 L70 42 L54.5 50.5 L59 62 L56 80 L50 98 L44 80 L41 62 L45.5 50.5 L30 42 L12 36 Z M17 49.5 L25 60 L37.5 63 L40 79 L27 68 Z M83 49.5 L75 60 L62.5 63 L60 79 L73 68 Z")
    val eyes = path("M14.5 40 L30 46 L41.5 52 L38 58.5 L25.5 56 Z M85.5 40 L70 46 L58.5 52 L62 58.5 L74.5 56 Z")
    val shade = path("M50 32.5 L55 35 L70 22 L100 15 L88 36 L70 42 L54.5 50.5 L59 62 L56 80 L50 98 Z M83 49.5 L75 60 L62.5 63 L60 79 L73 68 Z")
    val whole = path("M0 15 L30 22 L45 35 L50 32.5 L55 35 L70 22 L100 15 L88 36 L83 49 L73 68 L60 79 L56 80 L50 98 L44 80 L40 79 L27 68 L17 49 L12 36 Z")
    /** As a hundred units high: each letter and where it stands. */
    val name = Path().apply {
        val r = "M0 0 H60 L78 18 V44 L64 58.5 L80 100 H55.5 L41.5 64 H31 L22 73 V100 H0 Z M22 20 V44 H50 L56 38 V26 L50 20 Z"
        val a = "M32 0 H56 L88 100 H64.5 L44 33 L23.5 100 H0 Z"
        val p = "M0 0 H60 L78 18 V46 L60 64 H31 L22 73 V100 H0 Z M22 20 V44 H50 L56 38 V26 L50 20 Z"
        val t = "M0 0 H82 L75 20 H52 V91 L41 100 L30 91 V20 H7 Z"
        for ((x, d) in listOf(0f to r, 85f to a, 184f to p, 269f to t, 360f to r, 445f to a)) addPath(path(d), Offset(x, 0f))
        fillType = PathFillType.EvenOdd
    }
}

/** The bird itself, `size` wide, with its upper left corner at `at`. `outlined`: seen on any background. */
fun DrawScope.raptor(at: Offset, size: Float, mood: Mood, light: Boolean = false, glow: Float = 0.3f, outlined: Boolean = false) = translate(at.x, at.y) {
    scale(size / 100, size / 100, Offset.Zero) {
        val e = eye(mood)
        if (outlined) { drawPath(Bird.whole, Color(0xFF0A0C0F)); drawPath(Bird.whole, Color(0xFF0A0C0F), style = Stroke(9f, join = StrokeJoin.Miter)) }
        drawPath(Bird.wing, if (light) Color(0xFF0A0C0F) else Color(0xFFF2F5EC))
        drawPath(Bird.shade, if (light) Color(0xFF2C333A) else Color(0xFFB9C0B2))
        for (i in 3 downTo 1) drawPath(Bird.eyes, e.copy(alpha = glow * 0.36f), style = Stroke(i * 5f, join = StrokeJoin.Round))
        drawPath(Bird.eyes, if (light && (mood == Mood.Ready || mood == Mood.Working)) Color(0xFF7DB300) else e)
    }
}

@Composable
fun Raptor(size: Dp, mood: Mood = Mood.Ready, modifier: Modifier = Modifier) {
    val light = !LocalPaint.current.dark
    val works = mood == Mood.Working || mood == Mood.Thinking
    val beat = if (works) rememberInfiniteTransition(label = "beat").animateFloat(0.2f, 1f, infiniteRepeatable(tween(520), RepeatMode.Reverse), label = "beat") else null
    Canvas(modifier.size(size)) { raptor(Offset.Zero, this.size.width, mood, light, beat?.value ?: if (mood == Mood.Ready) 0.25f else 0.55f) }
}

/** The name as the logo has it. */
@Composable
fun Wordmark(height: Dp, modifier: Modifier = Modifier) {
    val c = LocalPaint.current.ink
    Canvas(modifier.size(height * 5.33f, height).semantics { contentDescription = "Raptra" }) { scale(this.size.height / 100, this.size.height / 100, Offset.Zero) { drawPath(Bird.name, c) } }
}

/** Two wings that open with the voice, the raptor between them. */
@Composable
fun Wings(level: Float, mood: Mood, modifier: Modifier = Modifier, bird: Dp = 44.dp) {
    val light = !LocalPaint.current.dark
    val phase by rememberInfiniteTransition(label = "wings").animateFloat(0f, (2 * PI).toFloat(), infiniteRepeatable(tween(1500, easing = LinearEasing)), label = "wings")
    val loud by animateFloatAsState(level, label = "loud")
    Canvas(modifier) {
        val (w, h) = size
        val head = bird.toPx()
        val near = eye(mood)
        val step = 9.dp.toPx()
        val count = ((w / 2 - head * 0.62f) / step).toInt().coerceIn(4, 18)
        for (i in 0 until count) {
            val u = i / (count - 1f)
            val beat = when (mood) {
                Mood.Listening -> 0.2f + loud * 0.8f * (0.7f + 0.3f * sin(phase * 2 - i * 0.75f))
                Mood.Thinking, Mood.Working -> 0.2f + 0.36f * max(0f, sin(phase - i * 0.42f)).pow(3)
                Mood.Ready -> 0.42f + 0.2f * sin(phase - i * 0.6f)
                else -> 0.2f
            }
            val tall = h * 0.92f * beat * (1 - u).pow(0.62f) + 2.dp.toPx()
            val x = head * 0.62f + i * step
            val lean = 3.dp.toPx() + tall * 0.42f
            val wide = step * (0.6f - 0.2f * u)
            val c = lerp(near, Volt, min(1f, u * 1.15f)).let { if (light) lerp(it, Color(0xFF1A1F24), 0.35f) else it }
            for (side in intArrayOf(-1, 1)) drawPath(Path().apply {
                moveTo(w / 2 + side * x, h); lineTo(w / 2 + side * (x + wide), h); lineTo(w / 2 + side * (x + wide + lean), h - tall); lineTo(w / 2 + side * (x + lean * 0.86f), h - tall * 0.8f); close()
            }, Brush.verticalGradient(listOf(c.copy(alpha = 0.95f * (1 - 0.72f * u)), c.copy(alpha = 0.2f * (1 - 0.72f * u))), h - tall, h))
        }
        raptor(Offset(w / 2 - head / 2, h - head), head, mood, light, 0.5f + loud * 0.5f)
    }
}

/** It is on its way: three chevrons that light up one after the other. */
@Composable
fun Hunt(size: Dp, modifier: Modifier = Modifier, color: Color = LocalPaint.current.pulse) {
    val at by rememberInfiniteTransition(label = "hunt").animateFloat(0f, 3f, infiniteRepeatable(tween(900, easing = LinearEasing)), label = "hunt")
    Canvas(modifier.size(size).semantics { contentDescription = "One moment" }) {
        val w = this.size.width
        for (i in 0..2) {
            val near = (1f - kotlin.math.abs(at - 0.5f - i)).coerceIn(0f, 1f)
            val y = w * (0.12f + 0.26f * i)
            drawPath(Path().apply { moveTo(w * 0.12f, y); lineTo(w * 0.5f, y + w * 0.24f); lineTo(w * 0.88f, y) }, color.copy(alpha = 0.18f + 0.82f * near), style = Stroke(w * 0.09f, cap = StrokeCap.Butt, join = StrokeJoin.Miter))
        }
    }
}

// Words

@Composable
internal fun Note(text: String, modifier: Modifier = Modifier, color: Color = LocalPaint.current.ink2, align: TextAlign? = null, lines: Int = Int.MAX_VALUE) = Text(text, modifier, color = color, fontSize = 14.sp, lineHeight = 20.sp, textAlign = align, maxLines = lines, overflow = TextOverflow.Ellipsis)

@Composable
internal fun Title(text: String, size: TextUnit = 24.sp, modifier: Modifier = Modifier, color: Color = LocalPaint.current.ink, align: TextAlign? = null, lines: Int = Int.MAX_VALUE) =
    Text(text, modifier, color = color, fontFamily = Narrow, fontWeight = FontWeight.Bold, fontSize = size, lineHeight = size * 1.18f, textAlign = align, maxLines = lines, overflow = TextOverflow.Ellipsis)

/** The name of a part: small, in capitals, with a short bar. Read aloud it is a normal word. */
@Composable
internal fun Part(text: String, modifier: Modifier = Modifier, color: Color = LocalPaint.current.ink2, bar: Color = LocalPaint.current.pulse) = Row(modifier, verticalAlignment = Alignment.CenterVertically) {
    Box(Modifier.size(14.dp, 3.dp).background(bar))
    Spacer(Modifier.width(8.dp))
    Text(text.uppercase(), Modifier.semantics { contentDescription = text }, color = color, fontFamily = Narrow, fontWeight = FontWeight.Bold, fontSize = 13.sp, letterSpacing = 1.2.sp)
}

/** A plate with two cut corners. `spark`: something is up with it, and its cut edge glows in that colour. */
@Composable
internal fun Card(modifier: Modifier = Modifier, spark: Color? = null, content: @Composable ColumnScope.() -> Unit) {
    val c = LocalPaint.current
    Box(modifier.fillMaxWidth()) {
        Column(Modifier.fillMaxWidth().clip(Large).background(c.sunken).border(1.dp, spark ?: c.edge, Large).padding(16.dp), content = content)
        if (spark != null) Canvas(Modifier.matchParentSize()) { val k = 16.dp.toPx(); val o = 1.5.dp.toPx(); drawLine(spark, Offset(size.width - k, o), Offset(size.width - o, k), 3.dp.toPx()) }
    }
}

// What is pressed

/** `main`: the one thing to do here. `color`: for what stops or warns. */
@Composable
internal fun Act(text: String, does: () -> Unit, modifier: Modifier = Modifier, main: Boolean = false, enabled: Boolean = true, color: Color? = null, @DrawableRes icon: Int? = null, high: Dp = 50.dp, about: String? = null) {
    val c = LocalPaint.current
    val on = if (main) c.onFill else color ?: c.ink
    Row(modifier.heightIn(min = high).clip(Medium).background(if (main) c.fill else c.raised).then(if (main) Modifier else Modifier.border(1.dp, color ?: c.edge, Medium)).clickable(enabled, role = Role.Button, onClick = does)
        .then(if (about != null) Modifier.semantics { contentDescription = about } else Modifier).padding(horizontal = 16.dp, vertical = 8.dp).alpha(if (enabled) 1f else 0.45f), Arrangement.Center, Alignment.CenterVertically) {
        if (icon != null) { Icon(painterResource(icon), null, Modifier.size(20.dp), tint = if (main) on else color ?: c.accentText); Spacer(Modifier.width(10.dp)) }
        Text(text, color = on, fontFamily = Narrow, fontWeight = FontWeight.Bold, fontSize = 16.sp, textAlign = TextAlign.Center)
    }
}

/** Words that can be pressed. */
@Composable
internal fun Say(text: String, does: () -> Unit, modifier: Modifier = Modifier, color: Color = LocalPaint.current.accentText) =
    Box(modifier.heightIn(min = 44.dp).clip(Small).clickable(role = Role.Button, onClick = does).padding(horizontal = 10.dp), Alignment.Center) { Text(text, color = color, fontFamily = Narrow, fontWeight = FontWeight.Bold, fontSize = 15.sp) }

/** A square with a sign on it. */
@Composable
internal fun Key(@DrawableRes icon: Int, about: String, does: () -> Unit, modifier: Modifier = Modifier, size: Dp = 48.dp, enabled: Boolean = true, plate: Color = Color.Transparent, tint: Color = LocalPaint.current.ink, line: Color? = null, sign: Dp = 24.dp) =
    Box(modifier.size(size).clip(Medium).background(plate).then(if (line != null) Modifier.border(1.dp, line, Medium) else Modifier).clickable(enabled, role = Role.Button, onClick = does).semantics { contentDescription = about }, Alignment.Center) {
        Icon(painterResource(icon), null, Modifier.size(sign), tint = if (enabled) tint else tint.copy(alpha = 0.35f))
    }

/** On or off: a slanted latch. */
@Composable
internal fun Latch(on: Boolean) {
    val c = LocalPaint.current
    val x by animateFloatAsState(if (on) 1f else 0f, label = "latch")
    Canvas(Modifier.size(46.dp, 24.dp)) {
        val o = Cut(7.dp).createOutline(size, layoutDirection, this) as Outline.Generic
        drawPath(o.path, lerp(c.raised, c.fill, x))
        drawPath(o.path, lerp(c.ink2, c.fill, x), style = Stroke(1.5.dp.toPx()))
        translate(6.dp.toPx() + x * 18.dp.toPx(), 5.dp.toPx()) {
            val k = 14.dp.toPx()
            drawPath(Path().apply { moveTo(k * 0.35f, 0f); lineTo(k * 1.15f, 0f); lineTo(k * 0.8f, k); lineTo(0f, k); close() }, lerp(c.ink2, c.onFill, x))
        }
    }
}

@Composable
internal fun Tick(on: Boolean, modifier: Modifier = Modifier, enabled: Boolean = true) {
    val c = LocalPaint.current
    Box(modifier.size(24.dp).alpha(if (enabled) 1f else 0.45f).clip(Cut(6.dp)).background(if (on) c.fill else c.raised).border(1.5.dp, if (on) c.fill else c.ink2, Cut(6.dp)), Alignment.Center) {
        if (on) Icon(painterResource(R.drawable.check), null, Modifier.size(17.dp), tint = c.onFill)
    }
}

@Composable
internal fun Choice(title: String, note: String?, on: Boolean, strong: Boolean = false, set: (Boolean) -> Unit) =
    Row(Modifier.fillMaxWidth().toggleable(on, role = Role.Switch, onValueChange = set).heightIn(min = 44.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f).padding(end = 14.dp)) { Text(title, fontWeight = if (strong) FontWeight.SemiBold else FontWeight.Normal); if (note != null) Note(note) }
        Latch(on)
    }

@Composable
internal fun <T> Pick(title: String, all: List<Pair<String, T>>, now: T, set: (T) -> Unit) {
    val c = LocalPaint.current
    Column {
        Text(title)
        Spacer(Modifier.height(8.dp))
        Row(Modifier.fillMaxWidth().clip(Medium).background(c.raised).border(1.dp, c.edge, Medium).padding(3.dp)) {
            for ((label, value) in all) Text(label, Modifier.weight(1f).clip(Small).selectable(value == now, role = Role.RadioButton) { set(value) }.background(if (value == now) c.fill else Color.Transparent).padding(vertical = 10.dp),
                color = if (value == now) c.onFill else c.ink2, fontFamily = Narrow, fontSize = 15.sp, fontWeight = FontWeight.Bold, textAlign = TextAlign.Center)
        }
    }
}

/** A diamond, as on the PC: full when it is done, hollow while it waits its turn. */
@Composable
internal fun Diamond(color: Color, full: Boolean, size: Dp = 12.dp, modifier: Modifier = Modifier) = Canvas(modifier.size(size)) {
    val w = this.size.width
    val p = Path().apply { moveTo(w / 2, 0f); lineTo(w, w / 2); lineTo(w / 2, w); lineTo(0f, w / 2); close() }
    if (full) drawPath(p, color) else drawPath(p, color, style = Stroke(1.5.dp.toPx()))
}

/** Where to aim: the four corners of a frame. */
fun DrawScope.brackets(from: Offset, to: Size, long: Float, thick: Float, color: Color) {
    val (x, y) = from
    val r = x + to.width
    val b = y + to.height
    for ((cx, cy, dx, dy) in listOf(floatArrayOf(x, y, 1f, 1f), floatArrayOf(r, y, -1f, 1f), floatArrayOf(x, b, 1f, -1f), floatArrayOf(r, b, -1f, -1f)))
        drawPath(Path().apply { moveTo(cx + dx * long, cy); lineTo(cx, cy); lineTo(cx, cy + dy * long) }, color, style = Stroke(thick, join = StrokeJoin.Miter))
}

/** A page of its own over everything else. The way back is up in the corner, or the back button of the phone. */
@Composable
internal fun Page(title: String, close: () -> Unit, under: String? = null, done: String? = null, underColor: Color = LocalPaint.current.ink2, scrolls: Boolean = true, content: @Composable ColumnScope.() -> Unit) {
    val c = LocalPaint.current
    androidx.activity.compose.BackHandler { close() }
    Surface(Modifier.fillMaxSize(), color = c.surface, contentColor = c.ink) {
        Column(Modifier.fillMaxSize().safeDrawingPadding()) {
            Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 12.dp, top = 10.dp, bottom = 10.dp), verticalAlignment = Alignment.CenterVertically) {
                Column(Modifier.weight(1f)) { Title(title, 24.sp, lines = 1); if (under != null) Note(under, color = underColor) }
                if (done != null) Act(done, close, main = true, high = 44.dp) else Key(R.drawable.close, "Close", close)
            }
            Box(Modifier.fillMaxWidth().height(1.dp).background(c.edge))
            Column(Modifier.fillMaxWidth().weight(1f).then(if (scrolls) Modifier.verticalScroll(rememberScrollState()) else Modifier).padding(horizontal = 16.dp), content = content)
        }
    }
}
