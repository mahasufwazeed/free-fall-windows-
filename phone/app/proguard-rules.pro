# The code reader finds its parts by name and makes them with their empty constructor; its own rules keep only the names.
-keep class * implements com.google.firebase.components.ComponentRegistrar { <init>(); }
# The library that hears the name looks for these by name.
-keep class com.k2fsa.sherpa.onnx.** { *; }
