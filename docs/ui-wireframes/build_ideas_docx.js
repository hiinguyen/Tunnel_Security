// Build the alternative-ideas Word document from spec_ideas.json + img_ideas/*.png.
// Run from this folder:  NODE_PATH=$APPDATA/npm/node_modules node build_ideas_docx.js
const fs = require("fs");
const path = require("path");
const {
  Document, Packer, Paragraph, TextRun, ImageRun, Table, TableRow, TableCell, WidthType, ShadingType,
  BorderStyle, AlignmentType, HeadingLevel, LevelFormat, PageOrientation, Footer, Header, PageNumber,
  VerticalAlign,
} = require("docx");

const OUT = path.join("..", "Y-tuong-wireframe-Station.docx");
const ideas = JSON.parse(fs.readFileSync("spec_ideas.json", "utf8"));

const FONT = "Arial";
const BLUE = "1F4EA3";
const GREY = "5B6573";
const CONTENT_W = 14838; // landscape A4 (16838) minus 2 x 1000 margins
const IMG_W = 860;
const IMG_H = Math.round((IMG_W * 900) / 1600);

// Recommendation tier for every idea. Keep in sync with the codes in idea_*.py.
const TIERS = {
  now: { label: "Làm ngay", fill: "DCE8F7", codes: ["N3", "D5", "A3", "S1", "V2", "K1", "C2"] },
  next: { label: "Giai đoạn 2", fill: "F4F6FA", codes: ["D1", "D2", "A1", "A2", "C1", "V1", "N1", "N2"] },
  later: { label: "Để sau", fill: "FFFFFF", codes: ["D3", "D4", "S2", "N4"] },
};
const tierOf = (code) => Object.values(TIERS).find((t) => t.codes.includes(code));
const missing = ideas.filter((i) => !tierOf(i.code)).map((i) => i.code);
if (missing.length) throw new Error(`No tier for: ${missing.join(", ")}`);

const run = (text, o = {}) => new TextRun({ text, font: FONT, ...o });
const para = (children, o = {}) =>
  new Paragraph({ children: Array.isArray(children) ? children : [run(children)], spacing: { after: 120 }, ...o });
const bullet = (text) =>
  new Paragraph({ numbering: { reference: "bullets", level: 0 }, children: [run(text, { size: 22 })], spacing: { after: 80 } });
const h1 = (text, pageBreakBefore = true) =>
  new Paragraph({ heading: HeadingLevel.HEADING_1, pageBreakBefore, children: [run(text, { bold: true, size: 36, color: BLUE })], spacing: { after: 140 } });
const h2 = (text, o = {}) =>
  new Paragraph({ heading: HeadingLevel.HEADING_2, children: [run(text, { bold: true, size: 26, color: BLUE })], spacing: { before: 200, after: 100 }, ...o });

const thin = { style: BorderStyle.SINGLE, size: 4, color: "C5CBD6" };
const borders = { top: thin, bottom: thin, left: thin, right: thin };

function cell(text, width, o = {}) {
  return new TableCell({
    width: { size: width, type: WidthType.DXA },
    borders,
    verticalAlign: VerticalAlign.CENTER,
    shading: o.fill ? { fill: o.fill, type: ShadingType.CLEAR, color: "auto" } : undefined,
    margins: { top: 80, bottom: 80, left: 120, right: 120 },
    children: [new Paragraph({
      alignment: o.center ? AlignmentType.CENTER : AlignmentType.LEFT,
      children: [run(text, { size: o.size || 21, bold: !!o.bold, color: o.color })],
    })],
  });
}

function table(widths, head, rows) {
  const header = new TableRow({
    tableHeader: true,
    children: head.map((t, i) => cell(t, widths[i], { fill: BLUE, bold: true, color: "FFFFFF", center: i === 0 })),
  });
  return new Table({ width: { size: CONTENT_W, type: WidthType.DXA }, columnWidths: widths, rows: [header, ...rows] });
}

function regionTable(regions) {
  const widths = [700, 2600, 5900, 5638];
  const rows = regions.map((r, idx) => {
    const fill = idx % 2 ? "F4F6FA" : undefined;
    return new TableRow({
      cantSplit: true,
      children: [
        cell(String(r.n), widths[0], { bold: true, center: true, fill, color: BLUE }),
        cell(r.name, widths[1], { bold: true, fill }),
        cell(r.shows, widths[2], { fill }),
        cell(r.purpose, widths[3], { fill }),
      ],
    });
  });
  return table(widths, ["#", "Vùng", "Hiển thị gì", "Mục đích"], rows);
}

function tradeoffTable(idea) {
  const half = CONTENT_W / 2;
  const col = (title, items, fill) => new TableCell({
    width: { size: half, type: WidthType.DXA },
    borders,
    shading: { fill, type: ShadingType.CLEAR, color: "auto" },
    margins: { top: 100, bottom: 100, left: 140, right: 140 },
    children: [
      new Paragraph({ spacing: { after: 80 }, children: [run(title, { bold: true, size: 22, color: BLUE })] }),
      ...items.map((t) => new Paragraph({ numbering: { reference: "bullets", level: 0 }, spacing: { after: 60 }, children: [run(t, { size: 21 })] })),
    ],
  });
  return new Table({
    width: { size: CONTENT_W, type: WidthType.DXA },
    columnWidths: [half, half],
    rows: [new TableRow({ cantSplit: true, children: [col("Ưu điểm", idea.pros, "EEF5EC"), col("Nhược điểm", idea.cons, "FBEFEF")] })],
  });
}

function fitBox(idea) {
  const tier = tierOf(idea.code);
  return new Table({
    width: { size: CONTENT_W, type: WidthType.DXA },
    columnWidths: [CONTENT_W],
    rows: [new TableRow({
      cantSplit: true,
      children: [new TableCell({
        width: { size: CONTENT_W, type: WidthType.DXA },
        borders: { top: thin, bottom: thin, right: thin, left: { style: BorderStyle.SINGLE, size: 24, color: BLUE } },
        shading: { fill: "F4F6FA", type: ShadingType.CLEAR, color: "auto" },
        margins: { top: 100, bottom: 100, left: 200, right: 140 },
        children: [
          new Paragraph({ spacing: { after: 60 }, children: [run("Khi nào nên chọn: ", { bold: true, size: 22, color: BLUE }), run(idea.fit, { size: 22 })] }),
          new Paragraph({ children: [run("Mức đề xuất: ", { bold: true, size: 22, color: BLUE }), run(tier.label, { bold: true, size: 22 })] }),
        ],
      })],
    })],
  });
}

function ideaSection(idea, firstInGroup) {
  const f = idea.figure;
  const data = fs.readFileSync(path.join("img_ideas", f.img));
  return [
    new Paragraph({
      heading: HeadingLevel.HEADING_2, pageBreakBefore: !firstInGroup, spacing: { before: firstInGroup ? 120 : 0, after: 80 },
      children: [run(`${idea.code}. ${idea.title}`, { bold: true, size: 32, color: BLUE })],
    }),
    para([run("Cửa sổ: ", { bold: true, size: 22, color: GREY }), run(idea.window, { size: 22, color: GREY })], { spacing: { after: 80 } }),
    ...idea.intro.map((t) => para(t, { spacing: { after: 80 } })),
    new Paragraph({
      alignment: AlignmentType.CENTER, spacing: { before: 60, after: 40 },
      children: [new ImageRun({
        type: "png", data, transformation: { width: IMG_W, height: IMG_H },
        altText: { title: f.caption, description: `${f.caption}. Vùng được đánh số ${f.regions.map((r) => r.n).join(", ")}.`, name: f.img },
      })],
    }),
    new Paragraph({ alignment: AlignmentType.CENTER, spacing: { after: 120 }, children: [run(f.caption, { italics: true, size: 20, color: GREY })] }),
    h2("Từng vùng trên hình", { pageBreakBefore: true }),
    regionTable(f.regions),
    h2("Đánh giá"),
    tradeoffTable(idea),
    new Paragraph({ spacing: { after: 120 }, children: [] }),
    fitBox(idea),
  ];
}

// -- grouping ------------------------------------------------------------
const groups = [];
ideas.forEach((i) => {
  let g = groups.find((x) => x.name === i.group);
  if (!g) {
    g = { name: i.group, ideas: [] };
    groups.push(g);
  }
  g.ideas.push(i);
});

const GROUP_INTRO = {
  "Dashboard và bố cục cửa sổ": "Năm cách khác để trình bày toàn cảnh trạm và sắp xếp cửa sổ, từ sơ đồ đơn giản hóa tới chế độ cho TV và cho máy chỉ có một màn hình.",
  "Cảnh báo và sự cố": "Ba cách tổ chức việc xử lý cảnh báo: theo bước, theo sự cố gộp, và theo chế độ tập trung khi có sự cố nghiêm trọng.",
  "Giám sát cảm biến": "Hai cách xem nhiều cảm biến cùng lúc mà không phải mở từng biểu đồ.",
  Camera: "Hai ý tưởng giúp hình ảnh đúng chỗ tự đến với người trực, và giúp tìm lại đoạn ghi nhanh.",
  "Thiết bị": "Hai cách nhìn thiết bị theo hướng chẩn đoán và bảo trì thay vì một bảng danh sách.",
  "Cấu hình": "Một cách chỉnh ngưỡng an toàn hơn: dựa trên dữ liệu thật và thấy trước hệ quả.",
  "Màn hình mới đề xuất": "Bốn màn hình hiện chưa có trong ứng dụng nhưng lấp các khoảng trống trong quy trình vận hành.",
};
const unknownGroups = groups.filter((g) => !GROUP_INTRO[g.name]).map((g) => g.name);
if (unknownGroups.length) throw new Error(`No intro for group: ${unknownGroups.join(", ")}`);

// -- front matter -------------------------------------------------------
const cover = [
  new Paragraph({ spacing: { before: 1800, after: 200 }, children: [run("Ý TƯỞNG WIREFRAME GIAO DIỆN", { bold: true, size: 56, color: BLUE })] }),
  new Paragraph({ spacing: { after: 120 }, children: [run("Ứng dụng Station - Hệ thống giám sát cống ngầm", { size: 32 })] }),
  new Paragraph({ spacing: { after: 600 }, children: [run(`${ideas.length} phương án thay thế và màn hình mới, mỗi phương án kèm wireframe, giải thích từng vùng và đánh giá`, { size: 26, color: GREY })] }),
  para([run("Trạm Nghĩa Đô · TRM-HN-001", { size: 24 })]),
  para([run("Ngày lập: 06/11/2026", { size: 24 })]),
  para([run("Tài liệu đi kèm: Thuyet-trinh-giao-dien-Station.docx (thiết kế gốc từng trang). Tài liệu này không thay thế thiết kế gốc mà đưa thêm lựa chọn để thảo luận.", { size: 22, color: GREY })], { spacing: { before: 600 } }),
];

const howToRead = [
  h1("Cách đọc tài liệu"),
  para("Mỗi ý tưởng có một mã (ví dụ D1, A2) và được trình bày theo cùng một khuôn:", { spacing: { after: 100 } }),
  bullet("Mô tả ngắn ý tưởng và cửa sổ nó thuộc về."),
  bullet("Hình wireframe có đánh số."),
  bullet("Bảng giải thích từng vùng: hiển thị gì, để làm gì."),
  bullet("Ưu điểm, nhược điểm và khi nào nên chọn, kèm mức đề xuất."),
  h2("Quy ước trên hình"),
  bullet("Hộp xám là một vùng của giao diện. Hình chỉ phác bố cục, chưa phải thiết kế màu sắc cuối cùng."),
  bullet("Vòng tròn xanh có số khớp với cột # của bảng bên dưới hình."),
  bullet("Hộp nét đứt xanh là thành phần có điều kiện, lớp phủ, hoặc vùng chỉ ra một chi tiết trong vùng lớn hơn."),
  bullet("Nền cam nhạt là dòng hoặc ô được làm nổi bật (bất thường, chưa xử lý)."),
  bullet("Hình tam giác, thoi, vuông, tròn, vòng rỗng lần lượt là Nghiêm trọng, Cao, Trung bình, Bình thường, Mất kết nối, như trong tài liệu thiết kế gốc."),
  h2("Mức đề xuất"),
  bullet("Làm ngay: giá trị vận hành cao và không phụ thuộc thay đổi lớn ở backend."),
  bullet("Giai đoạn 2: giá trị cao nhưng cần thêm dữ liệu hoặc quy tắc ở backend, hoặc nên làm sau khi trang gốc ổn định."),
  bullet("Để sau: hợp với một bối cảnh cụ thể (ứng dụng Center, TV phòng điều hành, mùa mưa) hoặc là sản phẩm mới."),
  para("Các ý tưởng không loại trừ nhau. Nhiều ý tưởng là chế độ xem thứ hai đặt cạnh thiết kế gốc.", { spacing: { before: 160 } }),
];

const SUMMARY_W = [900, 2900, 3700, 5338, 2000];
const summary = [
  h1("Tổng hợp các ý tưởng"),
  table(SUMMARY_W, ["Mã", "Nhóm", "Ý tưởng", "Một câu tóm tắt", "Mức đề xuất"],
    ideas.map((i, idx) => {
      const t = tierOf(i.code);
      const fill = idx % 2 ? "F4F6FA" : undefined;
      return new TableRow({
        cantSplit: true,
        children: [
          cell(i.code, SUMMARY_W[0], { bold: true, center: true, color: BLUE, fill }),
          cell(i.group, SUMMARY_W[1], { fill }),
          cell(i.title, SUMMARY_W[2], { bold: true, fill }),
          cell(i.intro[0], SUMMARY_W[3], { size: 19, fill }),
          cell(t.label, SUMMARY_W[4], { bold: true, fill: t.fill }),
        ],
      });
    })),
];

const body = groups.flatMap((g, gi) => [
  h1(`${gi + 1}. ${g.name}`),
  para(GROUP_INTRO[g.name], { spacing: { after: 100 } }),
  ...g.ideas.flatMap((i, k) => ideaSection(i, k === 0)),
]);

const roadmap = [
  h1(`${groups.length + 1}. Đề xuất kết hợp`),
  para("Một bộ giao diện hoàn chỉnh không cần chọn một ý tưởng duy nhất cho mỗi trang. Đề xuất dưới đây kết hợp thiết kế gốc với các ý tưởng theo ba đợt.", { spacing: { after: 160 } }),
  ...Object.values(TIERS).flatMap((t) => [
    h2(t.label),
    ...t.codes.map((code) => {
      const i = ideas.find((x) => x.code === code);
      return bullet(`${code} · ${i.title}: ${i.fit}`);
    }),
  ]),
  h2("Gợi ý bố cục khi kết hợp"),
  bullet("Dashboard: bản đồ gốc, thêm nút chuyển sang Sơ đồ tuyến (D1). Máy một màn hình dùng khung D5."),
  bullet("Cảnh báo: danh sách gốc là mặc định, sự cố Nghiêm trọng mở Chế độ tập trung (A3). Trưởng ca có thêm chế độ xem Kanban (A1)."),
  bullet("Giám sát cảm biến: Ma trận (S1) là mặc định, bấm ô để mở thẻ biểu đồ gốc."),
  bullet("Camera: lưới gốc, nút Xem lại ở mọi nơi dẫn về trình xem C2."),
  bullet("Ctrl+K (N3) hoạt động ở mọi cửa sổ."),
  h2("Giới hạn"),
  bullet("Các hình là wireframe phác bố cục, chưa phải thiết kế hình ảnh cuối cùng. Dữ liệu trên hình là dữ liệu minh họa."),
  bullet("Chưa kiểm thử với người trực thật. Mức đề xuất dựa trên năm nguyên tắc thiết kế của sản phẩm và việc đọc mã nguồn, chưa có số đo."),
  bullet("Một số ý tưởng cần dữ liệu backend hiện chưa có: chất lượng đường truyền gateway (V1), quy tắc gộp cảnh báo (A2), chỉ mục ghi hình (C2), nhật ký không sửa được (N2)."),
];

const doc = new Document({
  creator: "Nhóm phát triển Station",
  title: "Ý tưởng wireframe giao diện Station",
  description: "Các phương án thay thế và màn hình mới cho ứng dụng Station",
  styles: {
    default: { document: { run: { font: FONT, size: 22 } } },
    paragraphStyles: [
      { id: "Heading1", name: "Heading 1", basedOn: "Normal", next: "Normal", quickFormat: true, run: { size: 36, bold: true, font: FONT, color: BLUE }, paragraph: { spacing: { before: 240, after: 120 }, outlineLevel: 0 } },
      { id: "Heading2", name: "Heading 2", basedOn: "Normal", next: "Normal", quickFormat: true, run: { size: 26, bold: true, font: FONT, color: BLUE }, paragraph: { spacing: { before: 180, after: 100 }, outlineLevel: 1 } },
    ],
  },
  numbering: {
    config: [{ reference: "bullets", levels: [{ level: 0, format: LevelFormat.BULLET, text: "•", alignment: AlignmentType.LEFT, style: { paragraph: { indent: { left: 720, hanging: 360 } } } }] }],
  },
  sections: [{
    properties: { page: { size: { width: 11906, height: 16838, orientation: PageOrientation.LANDSCAPE }, margin: { top: 1000, bottom: 1000, left: 1000, right: 1000 } } },
    headers: { default: new Header({ children: [new Paragraph({ alignment: AlignmentType.RIGHT, children: [run("Ý tưởng wireframe giao diện Station", { size: 18, color: GREY })] })] }) },
    footers: { default: new Footer({ children: [new Paragraph({ alignment: AlignmentType.CENTER, children: [new TextRun({ children: ["Trang ", PageNumber.CURRENT, " / ", PageNumber.TOTAL_PAGES], font: FONT, size: 18, color: GREY })] })] }) },
    children: [...cover, ...howToRead, ...summary, ...body, ...roadmap],
  }],
});

Packer.toBuffer(doc).then((buf) => {
  fs.writeFileSync(OUT, buf);
  console.log(`wrote ${OUT} (${(buf.length / 1024).toFixed(0)} KB, ${ideas.length} ideas)`);
});
