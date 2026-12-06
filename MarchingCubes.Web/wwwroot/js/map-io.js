(() => {
  const prefix = "marchingcubes.map.slot.";

  function key(slot) {
    return prefix + String(slot);
  }

  function download(fileName, base64) {
    const bytes = Uint8Array.from(atob(base64), (c) => c.charCodeAt(0));
    const blob = new Blob([bytes], { type: "application/octet-stream" });
    const url = URL.createObjectURL(blob);
    const anchor = document.createElement("a");
    anchor.href = url;
    anchor.download = fileName;
    anchor.rel = "noopener";
    document.body.appendChild(anchor);
    anchor.click();
    anchor.remove();
    URL.revokeObjectURL(url);
  }

  let picked = null;
  let picking = false;

  function beginPick() {
    if (picking) {
      return;
    }

    picking = true;
    const input = document.createElement("input");
    input.type = "file";
    input.accept = ".mcubes,application/octet-stream";
    input.style.display = "none";
    input.addEventListener("change", () => {
      const file = input.files && input.files[0];
      input.remove();
      picking = false;
      if (!file) {
        return;
      }

      const reader = new FileReader();
      reader.onload = () => {
        const buffer = reader.result;
        if (!(buffer instanceof ArrayBuffer)) {
          return;
        }

        const bytes = new Uint8Array(buffer);
        let binary = "";
        const chunk = 0x8000;
        for (let i = 0; i < bytes.length; i += chunk) {
          binary += String.fromCharCode(...bytes.subarray(i, i + chunk));
        }

        picked = btoa(binary);
      };
      reader.onerror = () => {
        picked = null;
      };
      reader.readAsArrayBuffer(file);
    }, { once: true });
    document.body.appendChild(input);
    input.click();
  }

  function takePicked() {
    const value = picked;
    picked = null;
    return value;
  }

  window.marchingCubesMap = {
    saveSlot(slot, base64) {
      try {
        localStorage.setItem(key(slot), base64);
        return "";
      } catch (err) {
        return err && err.message ? String(err.message) : "Storage failed";
      }
    },
    loadSlot(slot) {
      try {
        return localStorage.getItem(key(slot));
      } catch {
        return null;
      }
    },
    hasSlot(slot) {
      try {
        return localStorage.getItem(key(slot)) !== null;
      } catch {
        return false;
      }
    },
    download,
    beginPick,
    takePicked,
  };
})();
