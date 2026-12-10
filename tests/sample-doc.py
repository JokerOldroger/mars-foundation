"""Regenerate the synthetic manuscript using python-docx."""
from pathlib import Path
from docx import Document
from docx.shared import Inches, Pt, RGBColor
doc=Document()
section=doc.sections[0]
section.page_width=Inches(8.5)
section.page_height=Inches(11)
section.left_margin=section.right_margin=section.top_margin=section.bottom_margin=Inches(1)
for style,size in (("Normal",12),("Title",18),("Heading 1",15)):
    s=doc.styles[style]
    s.font.name="Times New Roman";s.font.size=Pt(size);s.font.color.rgb=RGBColor(0,0,0)
doc.add_heading("Bench notes for review",0)
doc.add_paragraph("This synthetic manuscript contains two occurrences of the same sentence. The accompanying report identifies each passage by its surrounding text.")
doc.add_heading("Methods",1)
doc.add_paragraph("We waited 20 seconds. The signal stabilized. The interval was recorded in the instrument log.")
doc.add_heading("Results",1)
doc.add_paragraph("Warm-up took one minute. The signal stabilized. Further trials are needed to confirm repeatability.")
doc.core_properties.author="Dial Console"
doc.save(Path(__file__).resolve().parents[1]/"samples"/"bench-notes.docx")


