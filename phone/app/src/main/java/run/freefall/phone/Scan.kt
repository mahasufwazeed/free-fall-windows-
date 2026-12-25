package run.freefall.phone

import android.app.Activity
import android.util.Size
import androidx.activity.compose.BackHandler
import androidx.annotation.OptIn
import androidx.camera.core.CameraSelector
import androidx.camera.core.ExperimentalGetImage
import androidx.camera.core.ImageAnalysis
import androidx.camera.core.ImageProxy
import androidx.camera.core.Preview
import androidx.camera.core.resolutionselector.ResolutionSelector
import androidx.camera.core.resolutionselector.ResolutionStrategy
import androidx.camera.lifecycle.ProcessCameraProvider
import androidx.camera.view.PreviewView
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.content.ContextCompat
import androidx.core.view.WindowCompat
import androidx.lifecycle.compose.LocalLifecycleOwner
import com.google.mlkit.vision.barcode.BarcodeScanner
import com.google.mlkit.vision.barcode.BarcodeScannerOptions
import com.google.mlkit.vision.barcode.BarcodeScanning
import com.google.mlkit.vision.barcode.common.Barcode
import com.google.mlkit.vision.common.InputImage
import java.util.concurrent.Executors

/** The camera, looking for the code on the PC. The pictures are read on this phone and are never kept. */
@Composable
fun Scan(found: (String) -> Unit, failed: (String) -> Unit, close: () -> Unit) {
    val context = LocalContext.current
    val owner = LocalLifecycleOwner.current
    val view = remember { PreviewView(context).apply { implementationMode = PreviewView.ImplementationMode.COMPATIBLE } }
    var other by remember { mutableStateOf(false) }
    val done by rememberUpdatedState(found)
    val no by rememberUpdatedState(failed)
    BackHandler { close() }

    // White letters for the clock at the top, as long as the page is dark.
    DisposableEffect(Unit) {
        val bar = (context as? Activity)?.window?.let { WindowCompat.getInsetsController(it, it.decorView) }
        val before = bar?.isAppearanceLightStatusBars
        bar?.isAppearanceLightStatusBars = false
        onDispose { if (before != null) bar.isAppearanceLightStatusBars = before }
    }
    DisposableEffect(owner) {
        val worker = Executors.newSingleThreadExecutor()
        val reader = BarcodeScanning.getClient(BarcodeScannerOptions.Builder().setBarcodeFormats(Barcode.FORMAT_QR_CODE).build())
        val coming = ProcessCameraProvider.getInstance(context)
        var over = false
        coming.addListener({
            if (!over) try {
                val cameras = coming.get()
                val sharp = ResolutionSelector.Builder().setResolutionStrategy(ResolutionStrategy(Size(1280, 720), ResolutionStrategy.FALLBACK_RULE_CLOSEST_HIGHER_THEN_LOWER)).build()
                val look = ImageAnalysis.Builder().setBackpressureStrategy(ImageAnalysis.STRATEGY_KEEP_ONLY_LATEST).setResolutionSelector(sharp).build()
                look.setAnalyzer(worker) { picture ->
                    read(reader, picture) { text ->
                        if (over) return@read
                        if (text.startsWith("freefall://")) { over = true; done(text) } else other = true
                    }
                }
                val back = cameras.hasCamera(CameraSelector.DEFAULT_BACK_CAMERA)
                cameras.unbindAll()
                cameras.bindToLifecycle(owner, if (back) CameraSelector.DEFAULT_BACK_CAMERA else CameraSelector.DEFAULT_FRONT_CAMERA, Preview.Builder().build().also { it.surfaceProvider = view.surfaceProvider }, look)
            } catch (_: Exception) {
                over = true
                no("The camera did not start. Close other apps that use it, or paste the code instead.")
            }
        }, ContextCompat.getMainExecutor(context))
        onDispose {
            over = true
            // Not there yet: then there is nothing to give back.
            if (coming.isDone) runCatching { coming.get().unbindAll() }
            worker.shutdown()
            reader.close()
        }
    }

    Box(Modifier.fillMaxSize().background(Color.Black)) {
        AndroidView({ view }, Modifier.fillMaxSize())
        Box(Modifier.align(Alignment.Center).fillMaxWidth(0.72f).widthIn(max = 360.dp).aspectRatio(1f).border(3.dp, Color.White, RoundedCornerShape(24.dp)))
        val shade = Color(0xB3000000)
        Row(Modifier.fillMaxWidth().background(shade).windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Top + WindowInsetsSides.Horizontal)).padding(start = 20.dp, end = 8.dp, top = 6.dp, bottom = 6.dp), verticalAlignment = Alignment.CenterVertically) {
            Text("Scan the code on the PC", Modifier.weight(1f), color = Color.White, fontSize = 17.sp, fontWeight = FontWeight.SemiBold)
            IconButton(close) { Icon(painterResource(R.drawable.close), "Close", tint = Color.White) }
        }
        Text(if (other) "That is another code. Freefall shows its own on the PC: Settings, Phone, “Connect a phone”." else "On the PC: Settings, Phone, “Connect a phone”.",
            Modifier.align(Alignment.BottomCenter).fillMaxWidth().background(shade).windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Bottom + WindowInsetsSides.Horizontal)).padding(20.dp),
            color = Color.White, fontSize = 15.sp, lineHeight = 21.sp, textAlign = TextAlign.Center)
    }
}

/** Calls back on the main thread, and gives the picture back whatever happens: without that no next one comes. */
@OptIn(ExperimentalGetImage::class)
private fun read(reader: BarcodeScanner, picture: ImageProxy, found: (String) -> Unit) {
    val image = picture.image ?: return picture.close()
    try {
        reader.process(InputImage.fromMediaImage(image, picture.imageInfo.rotationDegrees))
            .addOnSuccessListener { all -> all.firstNotNullOfOrNull { it.rawValue }?.let(found) }
            .addOnCompleteListener { picture.close() }
    } catch (_: Exception) { picture.close() } // closed in the meantime
}
