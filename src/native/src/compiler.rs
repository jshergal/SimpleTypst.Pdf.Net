use typst::WorldExt;
use typst::diag::SourceDiagnostic;
use typst_layout::PagedDocument;
use typst_pdf::{PdfOptions, pdf};

use crate::world::{CompileWorld, TypstEngine};

/// Errors produced during Typst compilation or PDF export.
#[derive(Debug)]
pub enum CompileError {
    Compilation(String),
    PdfExport(String),
}

/// Compiles a UTF-8 Typst source string into PDF bytes using the given [`TypstEngine`].
pub fn compile_to_pdf(engine: &TypstEngine, source_text: String) -> Result<Vec<u8>, CompileError> {
    let world = engine.world(source_text);
    let warned = typst::compile::<PagedDocument>(&world);

    let document = match warned.output {
        Ok(doc) => doc,
        Err(errors) => {
            typst::comemo::evict(5);
            return Err(CompileError::Compilation(format_diagnostics(&world, &errors)));
        }
    };

    let pdf_result = pdf(&document, &PdfOptions::default());
    typst::comemo::evict(5);

    pdf_result.map_err(|errors| CompileError::PdfExport(format_diagnostics(&world, &errors)))
}

fn format_diagnostics(world: &CompileWorld<'_>, diagnostics: &[SourceDiagnostic]) -> String {
    let mut out = String::new();
    let main_source = world.main_source();

    for (idx, diag) in diagnostics.iter().enumerate() {
        if idx > 0 {
            out.push('\n');
        }

        if let Some(range) = world.range(diag.span) {
            let lines = main_source.lines();
            let line = lines.byte_to_line(range.start).map(|l| l + 1);
            let col = lines.byte_to_column(range.start).map(|c| c + 1);
            match (line, col) {
                (Some(l), Some(c)) => out.push_str(&format!("error ({l}:{c}): {}", diag.message)),
                _ => out.push_str(&format!("error: {}", diag.message)),
            }
        } else {
            out.push_str(&format!("error: {}", diag.message));
        }

        for hint in &diag.hints {
            out.push_str(&format!("\nhint: {}", hint.v));
        }
    }

    out
}
