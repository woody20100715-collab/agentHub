import struct
from pathlib import Path
from subprocess import Popen, PIPE

from PIL import Image

HERE = Path(__file__).resolve().parent
DESTINATION = HERE.parent / "AgentHub" / "Orbit.frames"
SIZE = (1920, 1080)
FRAME_BYTES = SIZE[0] * SIZE[1] * 3
FRAME_COUNT = 399


def pack():
    pending = DESTINATION.with_suffix(".pending")
    with Popen([str(HERE / "Prism.exe"), "overlay"], cwd=HERE, stdout=PIPE) as scene:
        with pending.open("wb") as output:
            output.write(struct.pack("<4s4I", b"AH01", *SIZE, 60, FRAME_COUNT))
            directory = output.tell()
            output.write(bytes((FRAME_COUNT + 1) * 4))
            offsets = []
            for index in range(FRAME_COUNT):
                data = scene.stdout.read(FRAME_BYTES)
                if len(data) != FRAME_BYTES:
                    raise RuntimeError(f"Frame {index} is incomplete")
                offsets.append(output.tell())
                frame = Image.frombytes("RGB", SIZE, data)
                frame.save(output, format="JPEG", quality=91, subsampling=2, optimize=True)
            if scene.stdout.read(1) or scene.wait() != 0:
                raise RuntimeError("Unexpected renderer output")
            offsets.append(output.tell())
            output.seek(directory)
            output.write(struct.pack(f"<{len(offsets)}I", *offsets))
    pending.replace(DESTINATION)
    print(DESTINATION, DESTINATION.stat().st_size, "bytes")


if __name__ == "__main__":
    pack()
