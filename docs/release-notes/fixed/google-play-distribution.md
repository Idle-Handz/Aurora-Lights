Google Play builds now consistently use store-managed app updates, including builds from the publishing workflow. Publishing rejects source without the Play configuration and validates native libraries and generated APK alignment before upload.
Play builds also enable supported R8 Java optimization and private-member
obfuscation, and include the deobfuscation map and optimization metadata for
Google Play diagnostics. Runtime acceptance is required for the optimized build.
