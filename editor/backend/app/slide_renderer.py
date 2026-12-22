from __future__ import annotations

import os
import subprocess
import tempfile
from pathlib import Path

from .storage import save_media_bytes


def render_pptx_slides_to_media(
    pptx_path: Path, session_id: str, width_px: int = 1280
) -> dict[int, str]:
    """Render each slide of pptx_path to PNG via PowerPoint COM (Windows) when available.

    Returns {1-based slide_number: media_url}. Returns {} gracefully if PowerPoint is unavailable.
    """
    if os.name != "nt" or os.environ.get("QPN_DISABLE_COM_RENDER") == "1":
        return {}

    result: dict[int, str] = {}
    with tempfile.TemporaryDirectory() as tmp_dir:
        out_dir = Path(tmp_dir)
        ps_script = (
            "$ErrorActionPreference = 'Stop'; "
            f"$fp = '{str(pptx_path).replace(chr(39), chr(39)*2)}'; "
            f"$outDir = '{str(out_dir).replace(chr(39), chr(39)*2)}'; "
            "$ppt = $null; $prs = $null; "
            "try { "
            "  $ppt = New-Object -ComObject PowerPoint.Application; "
            "  $prs = $ppt.Presentations.Open($fp, $true, $false, $false); "
            "  $w = $prs.PageSetup.SlideWidth; $h = $prs.PageSetup.SlideHeight; "
            f"  $pxW = {width_px}; $pxH = [int][Math]::Max(200, [Math]::Round($pxW * ($h / $w))); "
            "  for ($i = 1; $i -le $prs.Slides.Count; $i++) { "
            "    $outPng = Join-Path $outDir ('slide_' + $i + '.png'); "
            "    $prs.Slides[$i].Export($outPng, 'PNG', $pxW, $pxH); "
            "  } "
            "} finally { "
            "  if ($prs) { try { $prs.Close() } catch {} }; "
            "  if ($ppt) { try { $ppt.Quit() } catch {} }; "
            "}"
        )
        try:
            proc = subprocess.run(
                ["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", ps_script],
                capture_output=True,
                text=True,
                timeout=25,
                check=False,
            )
            if proc.returncode != 0:
                return {}
        except Exception:
            return {}

        for png_file in sorted(out_dir.glob("slide_*.png")):
            try:
                num = int(png_file.stem.split("_")[1])
                media_id, _ = save_media_bytes(session_id, png_file.read_bytes(), ".png")
                result[num] = f"/api/sessions/{session_id}/media/{media_id}"
            except Exception:
                continue

    return result
