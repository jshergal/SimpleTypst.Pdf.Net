use std::path::Path;
use std::sync::LazyLock;

use typst::diag::{FileError, FileResult};
use typst::foundations::{Bytes, Datetime, Duration};
use typst::syntax::{FileId, RootedPath, Source, VirtualPath, VirtualRoot};
use typst::text::{Font, FontBook};
use typst::utils::LazyHash;
use typst::{Library, LibraryExt, World};
use typst_kit::datetime::Time;
use typst_kit::fonts::{self, FontStore};

static MAIN_FILE_ID: LazyLock<FileId> = LazyLock::new(|| {
    FileId::new(RootedPath::new(
        VirtualRoot::Project,
        VirtualPath::new("main.typ").expect("valid static virtual path"),
    ))
});

/// Errors that can occur when initializing [`FontStore`] from system or filesystem paths.
#[derive(Debug)]
pub enum FontLoadError {
    NotFound(String),
    InvalidFontFile(String),
    Io { path: String, source: std::io::Error },
}

impl std::fmt::Display for FontLoadError {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        match self {
            Self::NotFound(path) => write!(f, "Font path does not exist: {path}"),
            Self::InvalidFontFile(path) => write!(f, "No valid font faces found in file: {path}"),
            Self::Io { path, source } => write!(f, "Failed to read font file '{path}': {source}"),
        }
    }
}

/// Shared compiler state containing the Typst standard library and loaded fonts.
///
/// This type is `Send + Sync` and safe to share concurrently across compilation calls.
pub struct TypstEngine {
    library: LazyHash<Library>,
    fonts: FontStore,
}

impl TypstEngine {
    /// Creates a new [`TypstEngine`] loading fonts from the requested sources.
    ///
    /// Custom `font_paths` (files or directories) are registered first so they take
    /// precedence over system and embedded fonts when family names overlap.
    pub fn new(
        include_system_fonts: bool,
        include_embedded_fonts: bool,
        font_paths: &[&str],
    ) -> Result<Self, FontLoadError> {
        let mut fonts = FontStore::new();

        for &raw_path in font_paths {
            load_custom_font_path(&mut fonts, Path::new(raw_path))?;
        }

        if include_system_fonts {
            fonts.extend(fonts::system());
        }

        if include_embedded_fonts {
            fonts.extend(fonts::embedded());
        }

        Ok(Self {
            library: LazyHash::new(Library::default()),
            fonts,
        })
    }

    /// Creates a transient [`CompileWorld`] for a single UTF-8 Typst source document.
    pub fn world<'a>(&'a self, source_text: String) -> CompileWorld<'a> {
        let main_id = *MAIN_FILE_ID;
        let main_bytes = Bytes::from_string(source_text.clone());
        let main_source = Source::new(main_id, source_text);

        CompileWorld {
            engine: self,
            main_id,
            main_source,
            main_bytes,
            time: Time::system(),
        }
    }
}

fn load_custom_font_path(fonts: &mut FontStore, path: &Path) -> Result<(), FontLoadError> {
    if !path.exists() {
        return Err(FontLoadError::NotFound(path.display().to_string()));
    }

    if path.is_dir() {
        fonts.extend(fonts::scan(path));
        return Ok(());
    }

    let data = std::fs::read(path).map_err(|source| FontLoadError::Io {
        path: path.display().to_string(),
        source,
    })?;

    let mut loaded_any = false;
    for font in Font::iter(Bytes::new(data)) {
        let info = font.info().clone();
        fonts.push((font, info));
        loaded_any = true;
    }

    if !loaded_any {
        return Err(FontLoadError::InvalidFontFile(path.display().to_string()));
    }

    Ok(())
}

/// Per-compilation Typst [`World`] backed by an in-memory UTF-8 main source and a shared [`TypstEngine`].
pub struct CompileWorld<'a> {
    engine: &'a TypstEngine,
    main_id: FileId,
    main_source: Source,
    main_bytes: Bytes,
    time: Time,
}

impl CompileWorld<'_> {
    pub fn main_source(&self) -> &Source {
        &self.main_source
    }
}

impl World for CompileWorld<'_> {
    fn library(&self) -> &LazyHash<Library> {
        &self.engine.library
    }

    fn book(&self) -> &LazyHash<FontBook> {
        self.engine.fonts.book()
    }

    fn main(&self) -> FileId {
        self.main_id
    }

    fn source(&self, id: FileId) -> FileResult<Source> {
        if id == self.main_id {
            Ok(self.main_source.clone())
        } else {
            Err(FileError::NotFound(id.vpath().get_without_slash().into()))
        }
    }

    fn file(&self, id: FileId) -> FileResult<Bytes> {
        if id == self.main_id {
            Ok(self.main_bytes.clone())
        } else {
            Err(FileError::NotFound(id.vpath().get_without_slash().into()))
        }
    }

    fn font(&self, index: usize) -> Option<Font> {
        self.engine.fonts.font(index)
    }

    fn today(&self, offset: Option<Duration>) -> Option<Datetime> {
        self.time.today(offset)
    }
}
