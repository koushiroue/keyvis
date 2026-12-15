use std::env;
use std::fs;
use std::path::{Path, PathBuf};

fn copy_if_newer(src: &Path, dst: &Path) {
    if !src.exists() {
        return;
    }

    let should_copy = match (fs::metadata(src), fs::metadata(dst)) {
        (Ok(s_meta), Ok(d_meta)) => match (s_meta.modified(), d_meta.modified()) {
            (Ok(s_time), Ok(d_time)) => s_time > d_time,
            _ => true,
        },
        _ => true,
    };

    if should_copy {
        if let Some(parent) = dst.parent() {
            let _ = fs::create_dir_all(parent);
        }
        let _ = fs::copy(src, dst);
    }
}

fn main() {
    println!("cargo:rerun-if-changed=settings.json");
    println!("cargo:rerun-if-changed=default-profile.json");
    println!("cargo:rerun-if-changed=build.rs");

    let Ok(manifest_dir) = env::var("CARGO_MANIFEST_DIR") else {
        return;
    };
    let Ok(out_dir) = env::var("OUT_DIR") else {
        return;
    };

    let target_dir: Option<PathBuf> = Path::new(&out_dir)
        .ancestors()
        .find(|p| p.file_name().is_some_and(|n| n == "build"))
        .and_then(|build_dir| build_dir.parent())
        .map(Path::to_path_buf);

    let Some(target_dir) = target_dir else {
        return;
    };

    let manifest_path = Path::new(&manifest_dir);
    for file in ["settings.json", "default-profile.json"] {
        copy_if_newer(&manifest_path.join(file), &target_dir.join(file));
    }
}
