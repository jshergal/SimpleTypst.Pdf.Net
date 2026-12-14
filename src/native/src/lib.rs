mod compiler;
mod world;

#[cfg(test)]
mod tests;

use std::panic::{AssertUnwindSafe, catch_unwind};
use std::ptr;

use crate::compiler::{CompileError, compile_to_pdf};
pub use crate::world::TypstEngine;

pub const TYPST_OK: i32 = 0;
pub const TYPST_ERR_NULL_POINTER: i32 = 1;
pub const TYPST_ERR_INVALID_UTF8: i32 = 2;
pub const TYPST_ERR_FONT_PATH: i32 = 3;
pub const TYPST_ERR_COMPILE: i32 = 4;
pub const TYPST_ERR_PDF_EXPORT: i32 = 5;
pub const TYPST_ERR_PANIC: i32 = 6;

/// Non-owning UTF-8 byte slice passed across the C FFI boundary.
#[repr(C)]
#[derive(Copy, Clone)]
pub struct TypstUtf8Slice {
    pub ptr: *const u8,
    pub len: usize,
}

/// Owned byte buffer allocated by Rust and freed via [`simple_typst_buffer_free`].
#[repr(C)]
pub struct TypstBuffer {
    pub ptr: *mut u8,
    pub len: usize,
}

impl Default for TypstBuffer {
    fn default() -> Self {
        Self { ptr: ptr::null_mut(), len: 0 }
    }
}

/// Result of a PDF compilation call, freed via [`simple_typst_result_free`].
#[repr(C)]
pub struct TypstPdfResult {
    pub pdf: TypstBuffer,
    pub error: TypstBuffer,
}

impl Default for TypstPdfResult {
    fn default() -> Self {
        Self {
            pdf: TypstBuffer::default(),
            error: TypstBuffer::default(),
        }
    }
}

fn vec_into_buffer(bytes: Vec<u8>) -> TypstBuffer {
    if bytes.is_empty() {
        return TypstBuffer::default();
    }
    let mut boxed: Box<[u8]> = bytes.into_boxed_slice();
    let len = boxed.len();
    let ptr = boxed.as_mut_ptr();
    std::mem::forget(boxed);
    TypstBuffer { ptr, len }
}

fn string_into_buffer(message: String) -> TypstBuffer {
    vec_into_buffer(message.into_bytes())
}

unsafe fn free_buffer(buf: &mut TypstBuffer) {
    if !buf.ptr.is_null() {
        let slice_ptr = ptr::slice_from_raw_parts_mut(buf.ptr, buf.len);
        // SAFETY: `buf.ptr` and `buf.len` originated from `Box::into_raw` / `mem::forget`
        // of a `Box<[u8]>` in `vec_into_buffer`.
        unsafe { drop(Box::from_raw(slice_ptr)) };
        buf.ptr = ptr::null_mut();
        buf.len = 0;
    }
}

unsafe fn slice_to_str<'a>(slice: TypstUtf8Slice) -> Result<&'a str, i32> {
    if slice.len == 0 {
        return Ok("");
    }
    if slice.ptr.is_null() {
        return Err(TYPST_ERR_NULL_POINTER);
    }
    // SAFETY: Caller guarantees `slice.ptr` is valid for `slice.len` bytes.
    let bytes = unsafe { std::slice::from_raw_parts(slice.ptr, slice.len) };
    std::str::from_utf8(bytes).map_err(|_| TYPST_ERR_INVALID_UTF8)
}

/// Creates a reusable [`TypstEngine`] configured with system fonts, embedded fonts,
/// and/or custom filesystem font paths (directories or font files).
///
/// # Safety
/// - `out_engine` must be a valid non-null pointer.
/// - If `font_paths_len > 0`, `font_paths` must point to `font_paths_len` valid [`TypstUtf8Slice`] values.
/// - `out_error` may be null; if non-null, any returned error buffer must be freed with [`simple_typst_buffer_free`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simple_typst_engine_create(
    include_system_fonts: bool,
    include_embedded_fonts: bool,
    font_paths: *const TypstUtf8Slice,
    font_paths_len: usize,
    out_engine: *mut *mut TypstEngine,
    out_error: *mut TypstBuffer,
) -> i32 {
    if out_engine.is_null() {
        return TYPST_ERR_NULL_POINTER;
    }
    if font_paths_len > 0 && font_paths.is_null() {
        return TYPST_ERR_NULL_POINTER;
    }

    // SAFETY: Pointers validated above.
    unsafe {
        *out_engine = ptr::null_mut();
        if !out_error.is_null() {
            *out_error = TypstBuffer::default();
        }
    }

    let result = catch_unwind(AssertUnwindSafe(|| {
        let mut parsed_paths = Vec::with_capacity(font_paths_len);
        if font_paths_len > 0 {
            // SAFETY: Caller guarantees `font_paths` points to `font_paths_len` valid slices.
            let slices = unsafe { std::slice::from_raw_parts(font_paths, font_paths_len) };
            for &slice in slices {
                match unsafe { slice_to_str(slice) } {
                    Ok(s) => parsed_paths.push(s),
                    Err(code) => {
                        let msg = if code == TYPST_ERR_NULL_POINTER {
                            "Font path slice pointer was null"
                        } else {
                            "Font path is not valid UTF-8"
                        };
                        return Err((code, msg.to_owned()));
                    }
                }
            }
        }

        TypstEngine::new(include_system_fonts, include_embedded_fonts, &parsed_paths)
            .map_err(|err| (TYPST_ERR_FONT_PATH, err.to_string()))
    }));

    match result {
        Ok(Ok(engine)) => {
            // SAFETY: `out_engine` is valid and non-null.
            unsafe { *out_engine = Box::into_raw(Box::new(engine)) };
            TYPST_OK
        }
        Ok(Err((code, msg))) => {
            if !out_error.is_null() {
                // SAFETY: `out_error` is valid and non-null.
                unsafe { *out_error = string_into_buffer(msg) };
            }
            code
        }
        Err(_) => {
            if !out_error.is_null() {
                unsafe {
                    *out_error = string_into_buffer("Internal panic in simple_typst_engine_create".to_owned());
                }
            }
            TYPST_ERR_PANIC
        }
    }
}

/// Destroys a [`TypstEngine`] created by [`simple_typst_engine_create`].
///
/// # Safety
/// `engine` must either be null or a pointer returned by [`simple_typst_engine_create`]
/// that has not already been destroyed and is no longer in use on any thread.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simple_typst_engine_destroy(engine: *mut TypstEngine) {
    if !engine.is_null() {
        // SAFETY: Caller guarantees exclusive ownership of a valid engine pointer.
        let _ = catch_unwind(AssertUnwindSafe(|| unsafe {
            drop(Box::from_raw(engine));
        }));
    }
}

/// Compiles a UTF-8 encoded Typst source buffer into PDF bytes.
///
/// # Safety
/// - `engine` must be a valid non-null pointer to a live [`TypstEngine`].
/// - `out_result` must be a valid non-null pointer to a [`TypstPdfResult`].
/// - If `source_len > 0`, `source_ptr` must be valid for `source_len` readable bytes.
/// - The caller must free `out_result` via [`simple_typst_result_free`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simple_typst_compile_pdf(
    engine: *const TypstEngine,
    source_ptr: *const u8,
    source_len: usize,
    out_result: *mut TypstPdfResult,
) -> i32 {
    if engine.is_null() || out_result.is_null() {
        return TYPST_ERR_NULL_POINTER;
    }

    // SAFETY: `out_result` is valid and non-null.
    unsafe { *out_result = TypstPdfResult::default() };

    if source_len > 0 && source_ptr.is_null() {
        unsafe {
            (*out_result).error = string_into_buffer("Source pointer was null".to_owned());
        }
        return TYPST_ERR_NULL_POINTER;
    }

    let result = catch_unwind(AssertUnwindSafe(|| {
        // SAFETY: `engine` is valid for the duration of this call; `source_ptr` is valid for `source_len` bytes.
        let engine_ref = unsafe { &*engine };
        let source_bytes = if source_len == 0 {
            &[]
        } else {
            unsafe { std::slice::from_raw_parts(source_ptr, source_len) }
        };

        let source_text = match std::str::from_utf8(source_bytes) {
            Ok(s) => s.to_owned(),
            Err(err) => {
                return Err((TYPST_ERR_INVALID_UTF8, format!("Source is not valid UTF-8: {err}")));
            }
        };

        compile_to_pdf(engine_ref, source_text).map_err(|err| match err {
            CompileError::Compilation(msg) => (TYPST_ERR_COMPILE, msg),
            CompileError::PdfExport(msg) => (TYPST_ERR_PDF_EXPORT, msg),
        })
    }));

    match result {
        Ok(Ok(pdf_bytes)) => {
            unsafe { (*out_result).pdf = vec_into_buffer(pdf_bytes) };
            TYPST_OK
        }
        Ok(Err((code, msg))) => {
            unsafe { (*out_result).error = string_into_buffer(msg) };
            code
        }
        Err(_) => {
            unsafe {
                (*out_result).error =
                    string_into_buffer("Internal panic in simple_typst_compile_pdf".to_owned());
            }
            TYPST_ERR_PANIC
        }
    }
}

/// Frees the buffers inside a [`TypstPdfResult`].
///
/// # Safety
/// `result` must be null or a valid pointer to a [`TypstPdfResult`] populated by this library.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simple_typst_result_free(result: *mut TypstPdfResult) {
    if !result.is_null() {
        // SAFETY: `result` is valid and non-null.
        unsafe {
            free_buffer(&mut (*result).pdf);
            free_buffer(&mut (*result).error);
        }
    }
}

/// Frees a [`TypstBuffer`] allocated by this library.
///
/// # Safety
/// `buffer` must be null or a valid pointer to a [`TypstBuffer`] populated by this library.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simple_typst_buffer_free(buffer: *mut TypstBuffer) {
    if !buffer.is_null() {
        // SAFETY: `buffer` is valid and non-null.
        unsafe { free_buffer(&mut *buffer) };
    }
}
