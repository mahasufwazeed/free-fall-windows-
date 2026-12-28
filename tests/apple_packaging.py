"""Check the shell scripts' failure paths without a Mac. Run from the repo root."""
import os
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path


class Packaging(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory(prefix="raptra build ")
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        for name in ["tools/mac_app.sh", "tools/mac.sh", "src/Raptra.Mac/Raptra.Mac.csproj",
                     "src/Raptra.Mac/Info.plist"]:
            dest = self.root / name
            dest.parent.mkdir(exist_ok=True, parents=True)
            shutil.copy(name, dest)
        for name in ["src/Raptra.Mac/raptra.icns", "src/Raptra/raptra_windows.py", "LICENSE"]:
            dest = self.root / name
            dest.parent.mkdir(exist_ok=True, parents=True)
            dest.touch()
        self.bin = self.root / "bin"
        self.bin.mkdir()
        self.lib = self.root / "out/libraptra.dylib"
        self.lib.parent.mkdir()
        self.lib.touch()
        self.stub("swiftc", "exit 2")
        self.stub("lipo", "touch reached-lipo")
        self.stub("python3", "exit 0")
        self.stub("dotnet", "mkdir -p out/publish; touch out/publish/Raptra out/publish/lib.dylib")
        self.stub("codesign", 'if [ "$1" = --verify ]; then exit 77; fi')
        self.stub("plutil", "exit 0")
        self.stub("ditto", "touch packaged")

    def stub(self, name, script):
        path = self.bin / name
        path.write_text("#!/bin/sh\n" + script + "\n")
        path.chmod(0o755)

    def build(self, name):
        env = dict(os.environ, PATH=str(self.bin) + os.pathsep + os.environ["PATH"])
        return subprocess.run(["sh", "tools/" + name + ".sh", "out"],
                              cwd=self.root, env=env, capture_output=True, text=True)

    def test_failed_compile_discards_old_library(self):
        self.assertNotEqual(self.build("mac").returncode, 0)
        self.assertFalse(self.lib.exists())
        self.assertFalse((self.root / "reached-lipo").exists())

    def test_lipo_takes_input_before_architectures(self):
        self.stub("swiftc", "exit 0")
        self.stub("lipo", """if [ "$1" = -create ]; then
    touch "$5"
else
    test -f "$1" && test "$2 $3 $4" = "-verify_arch arm64 x86_64"
fi""")
        self.stub("codesign", "exit 0")
        result = self.build("mac")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertTrue(self.lib.exists())

    def test_failed_signature_stops_packaging(self):
        self.assertEqual(self.build("mac_app").returncode, 77)
        self.assertFalse((self.root / "packaged").exists())

    def test_failed_brain_stops_packaging(self):
        self.stub("python3", "exit 42")
        self.assertEqual(self.build("mac_app").returncode, 42)
        self.assertFalse((self.root / "packaged").exists())


if __name__ == "__main__":
    unittest.main()
