"""Render the maintained VisionAuto operator guide to a searchable A4 PDF on Windows."""

import os
import re
from pathlib import Path
from xml.sax.saxutils import escape

from reportlab.lib import colors
from reportlab.lib.pagesizes import A4
from reportlab.lib.styles import ParagraphStyle
from reportlab.lib.units import mm
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.platypus import PageBreak, Paragraph, SimpleDocTemplate, Spacer, Table, TableStyle


DOCS = Path(__file__).resolve().parents[1]
SOURCE = DOCS / "VISIONAUTO_OPERATOR_GUIDE.md"
TARGET = DOCS / "exports" / "VISIONAUTO_OPERATOR_GUIDE.pdf"
WIDTH = A4[0] - 36 * mm - 12  # Frame has 6 pt padding on either side.
INK = "#172A35"
TEAL = "#145868"


def style(name, size, leading, **kwargs):
    return ParagraphStyle(name, fontName=kwargs.pop("fontName", "Guide"),
                          fontSize=size, leading=leading, wordWrap="CJK",
                          textColor=colors.HexColor(kwargs.pop("color", INK)), **kwargs)


body = style("Body", 10.2, 16, spaceAfter=5)
item = style("Item", 10.2, 16, spaceAfter=5, leftIndent=16, firstLineIndent=-16)
title = style("Title", 21, 29, fontName="GuideBold", spaceAfter=12, keepWithNext=True)
chapter = style("Chapter", 15, 21, fontName="GuideBold", color=TEAL,
                spaceBefore=12, spaceAfter=6, keepWithNext=True)
section = style("Section", 11.6, 17, fontName="GuideBold", spaceBefore=7,
                spaceAfter=5, keepWithNext=True)
code = style("Code", 9, 14, leftIndent=7, spaceAfter=2)
cell = style("Cell", 9.2, 14)
head = style("TableHead", 9.2, 14, color="#FFFFFF", fontName="GuideBold")


def inline(line):
    line = re.sub(r"\[([^\]]+)\]\([^)]+\)", r"\1", line)
    line = escape(line).replace(chr(96), "")
    return re.sub(r"\*\*(.+?)\*\*", r"<b>\1</b>", line)


def add_table(story, lines):
    rows = []
    for line in lines:
        values = line.strip("|").split("|")
        if all(re.fullmatch(r"\s*:?-+:?\s*", value) for value in values):
            continue
        rows.append([Paragraph(inline(value.strip()), cell if rows else head) for value in values])
    count = len(rows[0])
    ratios = {2: [0.31, 0.69], 3: [0.22, 0.39, 0.39]}.get(count, [1 / count] * count)
    table = Table(rows, colWidths=[WIDTH * n for n in ratios], repeatRows=1)
    table.setStyle(TableStyle([
        ("BACKGROUND", (0, 0), (-1, 0), colors.HexColor(TEAL)),
        ("ROWBACKGROUNDS", (0, 1), (-1, -1), [colors.HexColor("#F0F5F5"), colors.white]),
        ("VALIGN", (0, 0), (-1, -1), "TOP"),
        ("TOPPADDING", (0, 0), (-1, -1), 5), ("BOTTOMPADDING", (0, 0), (-1, -1), 5),
    ]))
    story.extend([table, Spacer(1, 5)])


class GuideDocument(SimpleDocTemplate):
    def afterFlowable(self, flowable):
        if isinstance(flowable, Paragraph) and flowable.style is chapter:
            label = flowable.getPlainText()
            self.canv.bookmarkPage(label)
            self.canv.addOutlineEntry(label, label, 0, False)


def page(canvas, doc):
    canvas.saveState()
    canvas.setFont("Guide", 8)
    canvas.setFillColor(colors.HexColor(TEAL))
    canvas.drawString(18 * mm, 12 * mm, "整合式影像處理軟體　／　VisionAuto 操作手冊")
    canvas.drawRightString(A4[0] - 18 * mm, 12 * mm, str(doc.page))
    canvas.restoreState()


def build():
    fonts = Path(os.environ["WINDIR"]) / "Fonts"
    for name, filename in [("Guide", "msjh.ttc"), ("GuideBold", "msjhbd.ttc")]:
        pdfmetrics.registerFont(TTFont(name, str(fonts / filename), subfontIndex=0))
    pdfmetrics.registerFontFamily("Guide", normal="Guide", bold="GuideBold")
    lines = SOURCE.read_text(encoding="utf-8-sig").splitlines()
    story, index = [], 0
    while index < len(lines):
        line = lines[index].strip()
        index += 1
        if not line or line.startswith("<!--"):
            continue
        if line.startswith("|"):
            start = index - 1
            while index < len(lines) and lines[index].strip().startswith("|"):
                index += 1
            add_table(story, [s.strip() for s in lines[start:index]])
        elif line.startswith(("~~~", chr(96) * 3)):
            while index < len(lines) and not lines[index].strip().startswith(line[:3]):
                story.append(Paragraph(escape(lines[index]).replace(" ", "&#160;"), code))
                index += 1
            index += 1
            story.append(Spacer(1, 4))
        else:
            fmt = body
            if line.startswith("#"):
                prefix, line = line.split(" ", 1)
                fmt = {"#": title, "##": chapter}.get(prefix, section)
                if fmt is chapter and line.split()[0] in {"2", "3", "5", "6", "7"}:
                    story.append(PageBreak())
            elif line.startswith("- ") or re.match(r"^\d+\.\s", line):
                fmt = item
                line = re.sub(r"^-\s", "•　", line)
            elif line.startswith("> "):
                line = line[2:]
            story.append(Paragraph(inline(line), fmt))
    TARGET.parent.mkdir(exist_ok=True)
    document = GuideDocument(str(TARGET), pagesize=A4, leftMargin=18 * mm,
                             rightMargin=18 * mm, topMargin=16 * mm, bottomMargin=20 * mm,
                             title=lines[0].lstrip("# "), author="整合式影像處理軟體")
    document.build(story, onFirstPage=page, onLaterPages=page)


if __name__ == "__main__":
    build()
