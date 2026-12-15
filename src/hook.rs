use eframe::egui;
use std::sync::atomic::{AtomicBool, AtomicI32, Ordering};
use std::sync::mpsc;
use std::sync::OnceLock;
use std::thread::{self, JoinHandle};
use windows::Win32::Foundation::{LPARAM, LRESULT, WPARAM};
use windows::Win32::System::LibraryLoader::GetModuleHandleW;
use windows::Win32::System::Threading::GetCurrentThreadId;
use windows::Win32::UI::WindowsAndMessaging::{
    CallNextHookEx, DispatchMessageW, GetMessageW, KBDLLHOOKSTRUCT, MSG, PostThreadMessageW,
    SetWindowsHookExW, TranslateMessage, UnhookWindowsHookEx, WH_KEYBOARD_LL, WM_KEYDOWN,
    WM_KEYUP, WM_QUIT, WM_SYSKEYDOWN, WM_SYSKEYUP,
};

const KEY_STATE_COUNT: usize = 256;

static KEY_STATES: [AtomicBool; KEY_STATE_COUNT] = [const { AtomicBool::new(false) }; KEY_STATE_COUNT];
static CAPTURING_VK: AtomicBool = AtomicBool::new(false);
static CAPTURED_VK: AtomicI32 = AtomicI32::new(-1);
static UI_CTX: OnceLock<egui::Context> = OnceLock::new();

pub struct GlobalKeyboardHook {
    thread_id: u32,
    join_handle: Option<JoinHandle<()>>,
}

impl GlobalKeyboardHook {
    pub fn start(ctx: egui::Context) -> Self {
        let _ = UI_CTX.set(ctx);
        for state in &KEY_STATES {
            state.store(false, Ordering::Relaxed);
        }
        CAPTURING_VK.store(false, Ordering::Relaxed);
        CAPTURED_VK.store(-1, Ordering::Relaxed);

        let (tid_tx, tid_rx) = mpsc::channel();
        let join_handle = thread::spawn(move || unsafe {
            let tid = GetCurrentThreadId();
            let _ = tid_tx.send(tid);

            let h_mod = GetModuleHandleW(None).unwrap_or_default();
            let hook = SetWindowsHookExW(WH_KEYBOARD_LL, Some(hook_callback), h_mod, 0).ok();

            let mut msg = MSG::default();
            while GetMessageW(&mut msg, None, 0, 0).0 > 0 {
                let _ = TranslateMessage(&msg);
                DispatchMessageW(&msg);
            }

            if let Some(h) = hook {
                let _ = UnhookWindowsHookEx(h);
            }
        });

        let thread_id = tid_rx.recv().unwrap_or(0);
        Self {
            thread_id,
            join_handle: Some(join_handle),
        }
    }

    pub fn set_capturing_vk(&self, capturing: bool) {
        if capturing {
            CAPTURED_VK.store(-1, Ordering::Release);
        }
        CAPTURING_VK.store(capturing, Ordering::Release);
    }

    pub fn take_captured_vk(&self) -> Option<i32> {
        let vk = CAPTURED_VK.swap(-1, Ordering::AcqRel);
        if vk >= 0 {
            Some(vk)
        } else {
            None
        }
    }

    pub fn is_pressed(&self, vk_code: i32) -> bool {
        usize::try_from(vk_code)
            .ok()
            .filter(|&i| i < KEY_STATE_COUNT)
            .is_some_and(|i| KEY_STATES[i].load(Ordering::Acquire))
    }
}

impl Drop for GlobalKeyboardHook {
    fn drop(&mut self) {
        CAPTURING_VK.store(false, Ordering::Release);
        if self.thread_id != 0 {
            unsafe {
                let _ = PostThreadMessageW(self.thread_id, WM_QUIT, WPARAM(0), LPARAM(0));
            }
        }
        if let Some(handle) = self.join_handle.take() {
            let _ = handle.join();
        }
    }
}

unsafe extern "system" fn hook_callback(code: i32, w_param: WPARAM, l_param: LPARAM) -> LRESULT {
    if code >= 0 {
        let msg = w_param.0 as u32;
        let is_down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
        let is_up = msg == WM_KEYUP || msg == WM_SYSKEYUP;

        if is_down || is_up {
            let info = &*(l_param.0 as *const KBDLLHOOKSTRUCT);
            let vk = info.vkCode as usize;
            let mut changed = false;

            if is_down && CAPTURING_VK.swap(false, Ordering::AcqRel) {
                CAPTURED_VK.store(vk as i32, Ordering::Release);
                changed = true;
            } else if vk < KEY_STATE_COUNT {
                let prev = KEY_STATES[vk].swap(is_down, Ordering::AcqRel);
                changed = prev != is_down;
            }

            if changed {
                if let Some(ctx) = UI_CTX.get() {
                    ctx.request_repaint();
                }
            }
        }
    }
    CallNextHookEx(None, code, w_param, l_param)
}
