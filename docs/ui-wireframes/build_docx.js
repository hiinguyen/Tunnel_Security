// Build the Word presentation from spec.json + img/*.png.
// Run from this folder:  NODE_PATH=$APPDATA/npm/node_modules node build_docx.js
const fs = require("fs");
const path = require("path");
const {
  Document, Packer, Paragraph, TextRun, ImageRun, Table, TableRow, TableCell, WidthType, ShadingType,
  BorderStyle, AlignmentType, HeadingLevel, LevelFormat, PageOrientation, Footer, Header, PageNumber,
  PageBreak, VerticalAlign,
} = require("docx");

const OUT = path.join("..", "Thuyet-trinh-giao-dien-Station.docx");
const spec = JSON.parse(fs.readFileSync("spec.json", "utf8"));

const FONT = "Arial";
const BLUE = "1F4EA3";
const GREY = "5B6573";
const CONTENT_W = 14838; // landscape A4 (16838) minus 2 x 1000 margins
const IMG_W = 920;
const IMG_H = Math.round((IMG_W * 900) / 1600);

const run = (text, o = {}) => new TextRun({ text, font: FONT, ...o });
const para = (children, o = {}) =>
  new Paragraph({ children: Array.isArray(children) ? children : [run(children)], spacing: { after: 120 }, ...o });
const bullet = (text) =>
  new Paragraph({ numbering: { reference: "bullets", level: 0 }, children: [run(text, { size: 22 })], spacing: { after: 80 } });

const thin = { style: BorderStyle.SINGLE, size: 4, color: "C5CBD6" };
const borders = { top: thin, bottom: thin, left: thin, right: thin };

function cell(text, width, o = {}) {
  return new TableCell({
    width: { size: width, type: WidthType.DXA },
    borders,
    verticalAlign: VerticalAlign.CENTER,
    shading: o.fill ? { fill: o.fill, type: ShadingType.CLEAR, color: "auto" } : undefined,
    margins: { top: 80, bottom: 80, left: 120, right: 120 },
    children: [
      new Paragraph({
        alignment: o.center ? AlignmentType.CENTER : AlignmentType.LEFT,
        children: [run(text, { size: o.size || 21, bold: !!o.bold, color: o.color })],
      }),
    ],
  });
}

function regionTable(regions) {
  const widths = [700, 2600, 5900, 5638];
  const header = new TableRow({
    tableHeader: true,
    children: ["#", "Vùng", "Hiển thị gì", "Mục đích"].map((t, i) =>
      cell(t, widths[i], { fill: BLUE, bold: true, color: "FFFFFF", center: i === 0 })),
  });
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
  return new Table({ width: { size: CONTENT_W, type: WidthType.DXA }, columnWidths: widths, rows: [header, ...rows] });
}

function figureBlock(f) {
  const data = fs.readFileSync(path.join("img", f.img));
  return [
    new Paragraph({
      alignment: AlignmentType.CENTER,
      spacing: { before: 60, after: 60 },
      children: [new ImageRun({
        type: "png", data, transformation: { width: IMG_W, height: IMG_H },
        altText: { title: f.caption, description: `${f.caption}. Vùng được đánh số ${f.regions.map((r) => r.n).join(", ")}.`, name: f.img },
      })],
    }),
    new Paragraph({ alignment: AlignmentType.CENTER, spacing: { after: 160 }, children: [run(f.caption, { italics: true, size: 20, color: GREY })] }),
  ];
}

function pageSection(p, index) {
  const out = [
    new Paragraph({ heading: HeadingLevel.HEADING_1, pageBreakBefore: true, children: [run(`${index}. ${p.title}`, { bold: true, size: 36, color: BLUE })], spacing: { after: 80 } }),
    para([run("Cửa sổ: ", { bold: true, size: 22, color: GREY }), run(p.window, { size: 22, color: GREY })], { spacing: { after: 100 } }),
    ...p.intro.map((t) => para(t, { spacing: { after: 100 } })),
  ];
  p.figures.forEach((f, i) => {
    if (i > 0) out.push(new Paragraph({ children: [new PageBreak()] }));
    out.push(...figureBlock(f));
    out.push(new Paragraph({ children: [run("Từng vùng trên hình", { bold: true, size: 26, color: BLUE })], heading: HeadingLevel.HEADING_2, spacing: { before: 120, after: 100 }, pageBreakBefore: i === 0 }));
    out.push(regionTable(f.regions));
  });
  if (p.notes && p.notes.length) {
    out.push(new Paragraph({ heading: HeadingLevel.HEADING_2, children: [run("Lưu ý tương tác", { bold: true, size: 26, color: BLUE })], spacing: { before: 240, after: 100 } }));
    p.notes.forEach((n) => out.push(bullet(n)));
  }
  return out;
}

// -- front matter -------------------------------------------------------
const cover = [
  new Paragraph({ spacing: { before: 1800, after: 200 }, children: [run("THUYẾT TRÌNH THIẾT KẾ GIAO DIỆN", { bold: true, size: 56, color: BLUE })] }),
  new Paragraph({ spacing: { after: 120 }, children: [run("Ứng dụng Station - Hệ thống giám sát cống ngầm", { size: 32 })] }),
  new Paragraph({ spacing: { after: 600 }, children: [run("Wireframe và mô tả từng trang, từng vùng hiển thị", { size: 26, color: GREY })] }),
  para([run("Trạm Nghĩa Đô · TRM-HN-001", { size: 24 })]),
  para([run("Ngày lập: 06/11/2026", { size: 24 })]),
  para([run("Tài liệu đi kèm: prototype tương tác (docs/ui-prototype/index.html) và báo cáo lý do thiết kế (docs/ui-redesign-report.md).", { size: 22, color: GREY })], { spacing: { before: 600 } }),
];

const howToRead = [
  new Paragraph({ heading: HeadingLevel.HEADING_1, pageBreakBefore: true, children: [run("Cách đọc tài liệu", { bold: true, size: 36, color: BLUE })], spacing: { after: 160 } }),
  para("Mỗi trang giao diện được trình bày theo cùng một khuôn: mục đích của trang, hình wireframe có đánh số, rồi bảng giải thích từng vùng được đánh số.", { spacing: { after: 160 } }),
  new Paragraph({ children: [run("Quy ước trên hình wireframe", { bold: true, size: 26, color: BLUE })], heading: HeadingLevel.HEADING_2, spacing: { after: 100 } }),
  bullet("Hộp xám là một vùng của giao diện. Hình chỉ phác bố cục, không phải thiết kế màu sắc cuối cùng."),
  bullet("Vòng tròn xanh có số nằm ở góc vùng, khớp với số ở cột # của bảng bên dưới."),
  bullet("Hộp nét đứt xanh là thành phần có điều kiện (chỉ hiện khi có sự kiện) hoặc lớp phủ lên vùng khác."),
  bullet("Dòng nền cam nhạt trong hình là dòng được làm nổi bật (chưa xác nhận hoặc bất thường)."),
  bullet("Các thanh xám là chỗ giữ cho chữ và số, nội dung thật sẽ khác."),
  bullet("Hình dạng tam giác, thoi, vuông, tròn, vòng rỗng là ngữ pháp mức độ nghiêm trọng, giải thích ở mục 2."),
  new Paragraph({ children: [run("Năm nguyên tắc thiết kế", { bold: true, size: 26, color: BLUE })], heading: HeadingLevel.HEADING_2, spacing: { before: 240, after: 100 } }),
  bullet("Thông tin hơn trang trí: mỗi chi tiết hiển thị đều mang dữ liệu hoặc trạng thái."),
  bullet("Mức độ nghiêm trọng không mơ hồ: không bao giờ chỉ dựa vào màu."),
  bullet("Mật độ cao nhưng vẫn quét được: màn hình càng lớn thì càng hiện nhiều thông tin."),
  bullet("Xây cho đúng việc: giống công cụ vận hành, không giống ứng dụng tiêu dùng."),
  bullet("Nhất quán: người trực học một lần, mọi trang lặp đúng mô hình đó."),
];

const toc = [
  new Paragraph({ heading: HeadingLevel.HEADING_1, pageBreakBefore: true, children: [run("Nội dung", { bold: true, size: 36, color: BLUE })], spacing: { after: 160 } }),
  ...spec.map((p, i) => para([run(`${i + 1}. `, { bold: true, size: 24, color: BLUE }), run(p.title, { size: 24 }), run(`   (${p.window})`, { size: 22, color: GREY })], { spacing: { after: 100 } })),
  para([run(`${spec.length + 1}. `, { bold: true, size: 24, color: BLUE }), run("Giới hạn và thứ tự triển khai", { size: 24 })], { spacing: { after: 100 } }),
];

const closing = [
  new Paragraph({ heading: HeadingLevel.HEADING_1, pageBreakBefore: true, children: [run(`${spec.length + 1}. Giới hạn và thứ tự triển khai`, { bold: true, size: 36, color: BLUE })], spacing: { after: 160 } }),
  new Paragraph({ heading: HeadingLevel.HEADING_2, children: [run("Giới hạn của tài liệu này", { bold: true, size: 26, color: BLUE })], spacing: { after: 100 } }),
  bullet("Các hình là wireframe phác bố cục, chưa phải thiết kế hình ảnh cuối cùng."),
  bullet("Nội dung các bảng mô tả thiết kế dự kiến. Trang Dashboard đã được cài vào ứng dụng WinUI và build thành công nhưng chưa chạy thử được trên máy lập tài liệu vì thiếu Windows App Runtime 1.8."),
  bullet("Các trang còn lại mới có thiết kế và prototype, chưa được cài vào ứng dụng."),
  bullet("Chưa có kiểm thử với người dùng thật. Các lập luận dựa vào năm nguyên tắc thiết kế và việc đọc mã nguồn."),
  new Paragraph({ heading: HeadingLevel.HEADING_2, children: [run("Thứ tự triển khai đề xuất", { bold: true, size: 26, color: BLUE })], spacing: { before: 240, after: 100 } }),
  bullet("Sửa các lỗi dữ liệu và bảo mật đã nêu trong báo cáo (không phụ thuộc thiết kế)."),
  bullet("Ngôn ngữ chung: khung trang phụ, hình và nhãn mức độ, ô đếm kiêm bộ lọc, hộp thoại xác nhận theo mức rủi ro."),
  bullet("Cảnh báo, vì có giá trị vận hành cao nhất."),
  bullet("Camera: ghim camera đang cảnh báo và giữ nguyên video."),
  bullet("Thiết bị: sửa bộ lọc và kiểm tra Node ID."),
  bullet("Giám sát cảm biến và Phân tích: thêm đường ngưỡng, bỏ dữ liệu mẫu."),
  bullet("Thư viện ảnh, Cấu hình, Người dùng, Đăng nhập."),
  para("Mỗi bước nên chạy thử trên máy có Windows App Runtime và chụp ảnh đối chiếu với wireframe trước khi sang bước sau.", { spacing: { before: 160 } }),
];

const doc = new Document({
  creator: "Nhóm phát triển Station",
  title: "Thuyết trình thiết kế giao diện Station",
  description: "Wireframe và mô tả từng trang của ứng dụng Station",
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
    headers: { default: new Header({ children: [new Paragraph({ alignment: AlignmentType.RIGHT, children: [run("Thuyết trình thiết kế giao diện Station", { size: 18, color: GREY })] })] }) },
    footers: { default: new Footer({ children: [new Paragraph({ alignment: AlignmentType.CENTER, children: [new TextRun({ children: ["Trang ", PageNumber.CURRENT, " / ", PageNumber.TOTAL_PAGES], font: FONT, size: 18, color: GREY })] })] }) },
    children: [...cover, ...howToRead, ...toc, ...spec.flatMap((p, i) => pageSection(p, i + 1)), ...closing],
  }],
});

Packer.toBuffer(doc).then((buf) => {
  fs.writeFileSync(OUT, buf);
  console.log(`wrote ${OUT} (${(buf.length / 1024).toFixed(0)} KB)`);
});
