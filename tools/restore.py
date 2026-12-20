"""Restore agentHub's pinned build inputs on a Windows development machine."""
import argparse
import hashlib
import os
from pathlib import Path
import shutil
import struct
import subprocess
import tarfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "src"
APP = SOURCE / "AgentHub"
VOICE = APP / "SpeechRuntime" / "assets"
CACHE = ROOT / ".cache" / "packages"
NUGET = "https://api.nuget.org/v3-flatcontainer/"
SHERPA = "https://github.com/k2-fsa/sherpa-onnx/releases/download/"
SENSE = "sherpa-onnx-sense-voice-zh-en-ja-ko-yue-int8-2024-07-17"
WHISPER = "sherpa-onnx-whisper-base"
WINDOWS = "sherpa-onnx-v2.0.4-win-x64-shared-MT-Release-lib"

def checksum(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest().lower()

def download(url, expected):
    CACHE.mkdir(parents=True, exist_ok=True)
    destination = CACHE / url.split("/")[-1]
    if destination.is_file() and checksum(destination) == expected:
        return destination
    pending = destination.with_suffix(destination.suffix + ".part")
    print("Downloading", destination.name, flush=True)
    subprocess.run(["curl.exe", "-fsSL", "--proto", "=https", "--proto-redir", "=https",
                    "--retry", "3", "--max-time", "900", "-o", str(pending), url], check=True)
    if checksum(pending) != expected:
        raise ValueError(f"SHA-256 mismatch: {destination.name}")
    pending.replace(destination)
    return destination

def copy_stream(source, destination):
    destination.parent.mkdir(exist_ok=True, parents=True)
    temp = destination.with_suffix(destination.suffix + ".part")
    with source, temp.open("wb") as output:
        shutil.copyfileobj(source, output, 1024*1024)
    temp.replace(destination)

def nuget(package, version, digest, paths=None):
    package_file = download(f"{NUGET}{package}/{version}/{package}.{version}.nupkg", digest)
    with zipfile.ZipFile(package_file) as archive:
        if paths is None:
            wix = SOURCE / "installer-tools" / "wix"
            paths = {entry.filename: wix/entry.filename for entry in archive.infolist()
                     if entry.filename.startswith("tools/") and not entry.is_dir()}
            if not all("tools/"+name in paths for name in ("candle.exe","light.exe")):
                raise ValueError("Invalid WiX toolset")
            if not all(target.resolve().is_relative_to(wix.resolve()) for target in paths.values()):
                raise ValueError("Unexpected build tool path")
        for member, target in paths.items():
            copy_stream(archive.open(member),target)

def archive_files(url,digest,members):
    payload = download(url,digest)
    remaining = dict(members)
    with tarfile.open(payload,mode="r|bz2",bufsize=1024*1024) as archive:
        for entry in archive:
            if entry.name not in remaining:
                continue
            if not entry.isfile() or entry.size>400*1024*1024:
                raise ValueError(f"Invalid payload {entry.name}")
            copy_stream(archive.extractfile(entry),VOICE/remaining.pop(entry.name))
            if not remaining:
                break
    if remaining:
        raise ValueError(f"Missing files: {list(remaining)}")

def restore_voice():
    archive_files(SHERPA + "asr-models/" + WHISPER + ".tar.bz2",
                  "911b2083efd7c0dca2ac3b358b75222660dc09fb716d64fbfc417ba6c99ff3de",
                  {WHISPER+"/base-encoder.int8.onnx":"encoder.onnx",WHISPER+"/base-decoder.int8.onnx":"decoder.onnx",
                   WHISPER+"/base-tokens.txt":"tokens.txt"})
    archive_files(SHERPA + "asr-models/" + SENSE + ".tar.bz2",
                  "7d1efa2138a65b0b488df37f8b89e3d91a60676e416f515b952358d83dfd347e",
                  {SENSE+"/model.int8.onnx":"sense-voice-small.int8.onnx",SENSE+"/tokens.txt":"sense-tokens.txt"})
    archive_files(SHERPA+"v2.0.4/"+WINDOWS+".tar.bz2",
                  "895a0160132486804490370626028fc97eac9c2fa3fcf6284b838ebbe4d15050",
                  {WINDOWS+"/lib/"+name:name for name in ("sherpa-onnx-c-api.dll","onnxruntime.dll","onnxruntime_providers_shared.dll")})
    vad=download(SHERPA+"asr-models/silero_vad.onnx","9e2449e1087496d8d4caba907f23e0bd3f78d91fa552479bb9c23ac09cbb1fd6")
    shutil.copyfile(vad,VOICE/vad.name)
    for line in (ROOT/"tools"/"voice.sha256").read_text(encoding="ascii").splitlines():
        expected, name = line.split()
        if checksum(VOICE/name)!=expected.lower():
            raise ValueError(f"Unexpected voice runtime: {name}")

def build_orbit():
    folder = SOURCE/"prism-launch"
    target = APP/"Orbit.frames"
    if target.exists():
        with target.open("rb") as stream:
            if stream.read(20)==struct.pack("<4s4I",b"AH01",1920,1080,60,399):
                offsets=struct.unpack("<400I",stream.read(1600))
                if offsets[-1]==target.stat().st_size and all(first<second for first,second in zip(offsets,offsets[1:])):
                    return
    import sys
    compiler=Path(os.environ["SystemRoot"])/"Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    subprocess.run([str(compiler),"/nologo","/target:exe","/platform:x64","/optimize+","/codepage:65001","/out:Prism.exe",
                    *sorted(path.name for path in folder.glob("*.cs"))],cwd=folder,check=True)
    subprocess.run([sys.executable,"pack.py"],cwd=folder,check=True)

def restore(setup):
    editor=APP/"Editor"
    nuget("avalonedit","6.3.1.120","8ac3e5aa2bb6178d92cbe72c7900a683fab0aee66a8eafa481611c444dbee3e3",
          {"lib/net462/ICSharpCode.AvalonEdit.dll":editor/"ICSharpCode.AvalonEdit.dll"})
    nuget("diffplex","1.9.0","a338f6304f1f4e3dc05cc520b88a88e3979c2d2e355a73844c2c421ba6c37a8e",
          {"lib/net45/DiffPlex.dll":editor/"DiffPlex.dll"})
    nuget("microsoft.windows.sdk.contracts","10.0.19041.1","7dc674587605f02b0b22266071834dd6e23efaeed0d615c2a7f1c2601c18698d",
          {"ref/netstandard2.0/"+name:APP/"BuildRefs"/name for name in
           ("Windows.WinMD","Windows.Foundation.FoundationContract.winmd","Windows.Foundation.UniversalApiContract.winmd")})
    if setup:
        nuget("wix","3.14.1","15d50463c73dce31fbea5440ac33af47e92d54d4188166d207e9e39577b8fe0f")
    for group,directory in (("voice",VOICE),("editor",editor)):
        directory.mkdir(exist_ok=True,parents=True)
        for license_file in (ROOT/"licenses"/group).glob("*.txt"):
            shutil.copyfile(license_file,directory/license_file.name)
    restore_voice()
    build_orbit()
    print("All inputs verified.")

if __name__=="__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("--installer",action="store_true")
    restore(parser.parse_args().installer)
