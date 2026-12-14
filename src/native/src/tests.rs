use std::fs;
use std::path::PathBuf;
use std::ptr;
use std::time::{SystemTime, UNIX_EPOCH};

use typst::World;

use crate::compiler::{CompileError, compile_to_pdf};
use crate::world::TypstEngine;
use crate::{
    TYPST_ERR_COMPILE, TYPST_ERR_FONT_PATH, TYPST_ERR_INVALID_UTF8, TYPST_ERR_NULL_POINTER,
    TYPST_OK, TypstBuffer, TypstPdfResult, TypstUtf8Slice, simple_typst_buffer_free,
    simple_typst_compile_pdf, simple_typst_engine_create, simple_typst_engine_destroy,
    simple_typst_result_free,
};

fn assert_valid_pdf(bytes: &[u8]) {
    assert!(bytes.starts_with(b"%PDF-1."), "Expected %PDF-1.x header");
    let tail_start = bytes.len().saturating_sub(64);
    let tail = String::from_utf8_lossy(&bytes[tail_start..]);
    assert!(tail.contains("%%EOF"), "Expected %%EOF trailer, got: {tail}");
}

fn temp_dir(name: &str) -> PathBuf {
    let nanos = SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .expect("system clock after epoch")
        .as_nanos();
    let dir = std::env::temp_dir().join(format!("simple_typst_pdf_test_{name}_{nanos}"));
    fs::create_dir_all(&dir).expect("create temp dir");
    dir
}

#[test]
fn compile_all_supported_elements_to_pdf() {
    let engine = TypstEngine::new(true, true, &[]).expect("create engine");

    let source = r##"
#set page(
  paper: "a4",
  header: [
    #text(size: 9pt, fill: rgb("#4b5563"))[Document Header — SimpleTypst]
    #line(length: 100%, stroke: 0.5pt + gray)
  ],
  footer: [
    #line(length: 100%, stroke: 0.5pt + gray)
    #context [
      Page #counter(page).display() of #counter(page).final().first()
    ]
  ],
)

= Report

Normal text, *bold markup text*, #text(weight: "bold")[explicit bold], and #underline[underlined text].

#text(fill: rgb("#dc2626"))[Red text] and #text(fill: blue)[Blue text].

#line(length: 100%, stroke: 1.5pt + rgb("#111827"))

#grid(
  columns: (1fr, 1fr, 1fr),
  gutter: 8pt,
  [*Column A*], [#underline[Column B]], [#text(fill: rgb("#059669"))[Column C]],
  [Cell 1], [Cell 2], [Cell 3],
)

#pagebreak()

Second page content with UTF-8: café, naïve, €100, — dash.
"##;

    let pdf = compile_to_pdf(&engine, source.to_owned()).expect("compile succeeds");
    assert_valid_pdf(&pdf);
}

#[test]
fn compile_empty_source_succeeds() {
    let engine = TypstEngine::new(false, true, &[]).expect("create engine");
    let pdf = compile_to_pdf(&engine, String::new()).expect("empty source compiles");
    assert_valid_pdf(&pdf);
}

#[test]
fn compile_invalid_typst_returns_diagnostic() {
    let engine = TypstEngine::new(false, true, &[]).expect("create engine");
    let err = compile_to_pdf(&engine, "#nonexistent_symbol_xyz()".to_owned())
        .expect_err("expected compilation error");

    match err {
        CompileError::Compilation(msg) => {
            assert!(msg.contains("error (1:2):"), "Expected line/col in diagnostic: {msg}");
        }
        other => panic!("Unexpected error variant: {other:?}"),
    }
}

#[test]
fn custom_font_file_and_directory_loading() {
    // Extract a real font binary from Typst's embedded fonts so the test is self-contained.
    let seed_engine = TypstEngine::new(false, true, &[]).expect("seed engine");
    let seed_world = seed_engine.world(String::new());
    let sample_font = seed_world.font(0).expect("embedded font at index 0");
    let family_name = sample_font.info().family.clone();
    let font_bytes = sample_font.data().as_slice().to_vec();

    let dir = temp_dir("fonts");
    let font_file = dir.join("CustomSampleFont.ttf");
    fs::write(&font_file, &font_bytes).expect("write temp font file");

    let source = format!("#set text(font: \"{family_name}\")\nHello from custom font!");

    // 1. Load directly via font file path (no system fonts, no embedded fonts).
    let file_path_str = font_file.to_str().expect("utf8 path");
    let file_engine = TypstEngine::new(false, false, &[file_path_str]).expect("file font engine");
    let pdf_from_file = compile_to_pdf(&file_engine, source.clone()).expect("compile with file font");
    assert_valid_pdf(&pdf_from_file);

    // 2. Load via font directory path (no system fonts, no embedded fonts).
    let dir_path_str = dir.to_str().expect("utf8 dir");
    let dir_engine = TypstEngine::new(false, false, &[dir_path_str]).expect("dir font engine");
    let pdf_from_dir = compile_to_pdf(&dir_engine, source).expect("compile with dir font");
    assert_valid_pdf(&pdf_from_dir);

    let _ = fs::remove_dir_all(&dir);
}

#[test]
fn nonexistent_font_path_returns_error() {
    let err = TypstEngine::new(false, false, &["/nonexistent/path/to/fonts_12345"])
        .err()
        .expect("missing font path should fail");
    assert!(err.to_string().contains("does not exist"));
}

#[test]
fn ffi_roundtrip_and_error_handling() {
    unsafe {
        let mut engine: *mut TypstEngine = ptr::null_mut();
        let mut error = TypstBuffer::default();

        let status = simple_typst_engine_create(
            true,
            true,
            ptr::null(),
            0,
            &mut engine,
            &mut error,
        );
        assert_eq!(status, TYPST_OK);
        assert!(!engine.is_null());
        assert!(error.ptr.is_null());

        // Valid compile
        let src = b"*Hello* #underline[FFI]!";
        let mut result = TypstPdfResult::default();
        let compile_status = simple_typst_compile_pdf(engine, src.as_ptr(), src.len(), &mut result);
        assert_eq!(compile_status, TYPST_OK);
        assert!(!result.pdf.ptr.is_null());
        assert!(result.pdf.len > 0);
        let pdf_slice = std::slice::from_raw_parts(result.pdf.ptr, result.pdf.len);
        assert_valid_pdf(pdf_slice);
        simple_typst_result_free(&mut result);
        assert!(result.pdf.ptr.is_null());

        // Empty source with null pointer (matches C# fixed on empty span)
        let empty_status = simple_typst_compile_pdf(engine, ptr::null(), 0, &mut result);
        assert_eq!(empty_status, TYPST_OK);
        simple_typst_result_free(&mut result);

        // Invalid UTF-8
        let bad_utf8 = [0xffu8, 0xfe, 0xfd];
        let utf8_status =
            simple_typst_compile_pdf(engine, bad_utf8.as_ptr(), bad_utf8.len(), &mut result);
        assert_eq!(utf8_status, TYPST_ERR_INVALID_UTF8);
        assert!(!result.error.ptr.is_null());
        simple_typst_result_free(&mut result);

        // Compilation error
        let bad_typst = b"#unknown_func()";
        let err_status =
            simple_typst_compile_pdf(engine, bad_typst.as_ptr(), bad_typst.len(), &mut result);
        assert_eq!(err_status, TYPST_ERR_COMPILE);
        let err_bytes = std::slice::from_raw_parts(result.error.ptr, result.error.len);
        let err_msg = std::str::from_utf8(err_bytes).expect("utf8 error");
        assert!(err_msg.contains("unknown variable"));
        simple_typst_result_free(&mut result);

        // Null pointer guards
        assert_eq!(
            simple_typst_compile_pdf(ptr::null(), src.as_ptr(), src.len(), &mut result),
            TYPST_ERR_NULL_POINTER
        );
        assert_eq!(
            simple_typst_compile_pdf(engine, src.as_ptr(), src.len(), ptr::null_mut()),
            TYPST_ERR_NULL_POINTER
        );

        simple_typst_engine_destroy(engine);

        // Missing font path via FFI
        let bad_path = b"/definitely_missing_font_dir_xyz";
        let slices = [TypstUtf8Slice {
            ptr: bad_path.as_ptr(),
            len: bad_path.len(),
        }];
        let mut bad_engine: *mut TypstEngine = ptr::null_mut();
        let bad_status = simple_typst_engine_create(
            false,
            false,
            slices.as_ptr(),
            slices.len(),
            &mut bad_engine,
            &mut error,
        );
        assert_eq!(bad_status, TYPST_ERR_FONT_PATH);
        assert!(bad_engine.is_null());
        assert!(!error.ptr.is_null());
        simple_typst_buffer_free(&mut error);
        assert!(error.ptr.is_null());
    }
}
