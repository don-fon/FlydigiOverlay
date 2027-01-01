"""Read-only Flydigi Space Station 4.2.3.1 F5 cache probe. Python 3."""
import argparse
import os
import time
from pathlib import Path

ROOT = Path(os.getenv("ProgramFiles", "C:/Program Files")) / "Flydigi Space Station/Configs/Controller/f5"
BUTTONS = ("Up Right Down Left A B Select X Y Start LB RB LT RT L3 R3 "
           "C Z M1 M2 M3 M4 LM RM FN Turbo 26 Home").split()
KEYS = {188: ",", 190: ".", 219: "[", 221: "]", 32: "Space", 13: "Enter",
        16: "Shift", 17: "Ctrl", 18: "Alt", 27: "Esc", 9: "Tab"}
KEYS.update({i: chr(i) for i in (*range(48, 58), *range(65, 91))})
KEYS.update({112+i: f"F{i+1}" for i in range(24)})


def fields(data):
    """Decode the protobuf wire types used in the inspected messages."""
    pos = 0

    def varint():
        nonlocal pos
        value = 0
        for shift in range(0, 70, 7):
            byte = data[pos]
            pos += 1
            value |= (byte & 127) << shift
            if byte < 128:
                return value
        raise ValueError("Invalid varint")

    while pos < len(data):
        tag = varint()
        key, wire = divmod(tag, 8)
        if not key:
            raise ValueError("Invalid field")
        if wire == 0:
            yield key, varint()
        else:
            size = varint() if wire == 2 else {1: 8, 5: 4}[wire]
            if pos + size > len(data):
                raise ValueError("Partial record")
            yield key, data[pos:pos+size]
            pos += size


def describe(raw, slots):
    profile = dict(fields(raw))
    matches = [str(i) for i, slot in enumerate(slots, 1) if slot == raw]
    name = profile[5].decode("utf-8")
    result = [f"Cache: {name} | matching slots: {', '.join(matches) or 'none'}"]
    seen = set()
    for field, entry in fields(profile[7]):
        if field != 1:
            continue
        item = dict(fields(entry))
        source = item.get(1, 0)
        seen.add(source)
        target = dict(fields(item[3]))
        if item.get(2, 0):
            label = f"unparsed type {item[2]}"
        elif 2 in target:
            vk = target[2]
            label = "Keyboard " + KEYS.get(vk, f"VK 0x{vk:02X}")
        elif target.get(1) == source:
            continue
        elif 1 in target:
            label = "Controller " + BUTTONS[target[1]]
        else:
            label = "unparsed"
        result.append(f"  {BUTTONS[source]} -> {label}")
    if not set(range(24)).issubset(seen):
        raise ValueError("Incomplete F5 mapping")
    return "\n".join(result)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--watch", action="store_true")
    parser.add_argument("--root", type=Path, default=ROOT)
    args = parser.parse_args()
    previous = None
    while True:
        results = []
        for index, path in enumerate(sorted((args.root / "cache").glob("*.dat")), 1):
            try:
                onboard = args.root / "onboard" / path.name
                slots = [v for k, v in fields(onboard.read_bytes()) if k == 1] if onboard.exists() else []
                results.append(f"Device {index} " + describe(path.read_bytes(), slots))
            except (OSError, ValueError, TypeError, KeyError, IndexError, AttributeError):
                results.append(f"Device {index} cache unavailable or unsupported")
        output = "\n".join(results) or "No F5 cache found"
        if output != previous:
            print(output, flush=True)
            previous = output
        if not args.watch:
            break
        time.sleep(0.5)


if __name__ == "__main__":
    main()
