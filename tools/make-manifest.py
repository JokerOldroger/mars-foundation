"""Build a write list from partitioned binaries. Preserve the NVS region."""
import argparse
import hashlib
import json
import pathlib
import shutil
import struct

def make(device, source, output, boot_app=None):
    source = pathlib.Path(source)
    if device == "DualKey":
        meta = json.loads((source / "flasher_args.json").read_text())
        pieces = [(int(k, 0), source / v) for k, v in meta["flash_files"].items()]
        app_name = "DualKey.bin"
    else:
        app_name = "Dial.ino.bin"
        pieces = [(0, source / "Dial.ino.bootloader.bin"), (0x8000, source / "Dial.ino.partitions.bin"),
                  (0xe000, pathlib.Path(boot_app)), (0x10000, source / app_name)]
    target = pathlib.Path(output) / device
    target.mkdir(parents=True, exist_ok=True)
    segments = []
    partitions = []
    end = 0
    for offset, path in sorted(pieces):
        data = path.read_bytes()
        if offset < end or not data or offset + len(data) > 8 * 1024 * 1024:
            raise ValueError("Invalid flash layout")
        end = offset + len(data)
        if offset == 0x8000:
            for i in range(0,len(data)-31,32):
                magic,typ,sub,addr,size,label,_ = struct.unpack_from("<HBBII16sI",data,i)
                if magic != 0x50aa: break
                partitions.append({"name":label.rstrip(b"\0").decode(),"address":addr,"size":size,"type":typ,"subtype":sub})
        shutil.copyfile(path, target / path.name)
        segments.append({"file":path.name,"address":offset,"size":len(data),"sha256":hashlib.sha256(data).hexdigest()})
    nvs = next(p for p in partitions if p["name"]=="nvs")
    for seg in segments:
        if seg["address"] < nvs["address"]+nvs["size"] and seg["address"]+seg["size"] > nvs["address"]:
            raise ValueError("Image overlaps NVS")
    manifest={"device":device,"chip":"esp32s3","version":"0.2.0" if device=="Dial" else "0.1.0","protocol":1,"sizeMB":8,"partitions":partitions,"segments":segments,"applicationBytes":(source/app_name).stat().st_size}
    (target/"manifest.json").write_text(json.dumps(manifest,indent=2))
    print(device, manifest["applicationBytes"], "application bytes")

if __name__ == "__main__":
    p=argparse.ArgumentParser();p.add_argument("device",choices=("Dial","DualKey"));p.add_argument("source");p.add_argument("output");p.add_argument("--boot-app")
    a=p.parse_args();make(a.device,a.source,a.output,a.boot_app)

