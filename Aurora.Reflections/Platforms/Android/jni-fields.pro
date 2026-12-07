# .NET for Android 36.1.118 generates JNI method keeps but omits field keeps.
# Name preservation alone still permits R8 to remove fields accessed from C#.
# Keep public/protected fields on surviving types, including SecureStorage's
# encryption enums and AndroidX Insets. Private implementation remains optimizable.
# Regression: dotnet/android#12535, reproduced by Play candidate 218798067.
-keepclassmembers class ** {
    public protected <fields>;
}
