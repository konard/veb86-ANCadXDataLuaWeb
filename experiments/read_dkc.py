"""Extract text tables from downloaded Combitech PDFs for source checks."""
from pathlib import Path
import sys
from pypdf import PdfReader

for filename in sys.argv[1:]:
    path = Path(filename)
    for number, page in enumerate(PdfReader(path).pages, 1):
        path.with_name(f'{path.stem}-{number:02d}.txt').write_text(
            page.extract_text(extraction_mode='layout'), encoding='utf8')
