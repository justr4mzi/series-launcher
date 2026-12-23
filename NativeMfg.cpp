// Headless adapter for MFG Unlocker 1.7.3 (MIT, Michael Robles).
// No overlay, hotkeys or swap chain takeover.
#include "host_unlock.h"
#include "sdk_pacing.h"
#include <exception>
#include <cstdio>

// Only the DX12 pacer is linked: no overlay, Vulkan host or latency probe.
extern "C" IMAGE_DOS_HEADER __ImageBase;
namespace xess_mod {
HMODULE Self() noexcept { return reinterpret_cast<HMODULE>(&__ImageBase); }
void WriteLog(const char* stage, const std::string& fields) noexcept {
    if (!std::strcmp(stage, "extra_pacing") || !std::strcmp(stage, "extra_pacing_hook") ||
        !std::strcmp(stage, "extra_pacing_skipped"))
        std::fprintf(stderr, "Series: %s %s\n", stage, fields.c_str());
}
}
namespace optiscaler_host { uint32_t MenuBackBuffers() noexcept { return 8; } }
namespace latency_probe { void XefgOutput(uint64_t, bool) noexcept {} }
namespace xvk {
void SetOutputFrame(uint64_t, bool) noexcept {}
void ClearOutputFrame() noexcept {}
}


static thread_local const char* lastReason = "not_registered";
extern "C" __declspec(dllexport) const char* SeriesPacingReason() noexcept {
    return lastReason;
}
extern "C" __declspec(dllexport) int SeriesPacing(HMODULE fg, void* context, uint64_t generation,
                                                  ID3D12Device* device, unsigned op) noexcept {
    if (op == 1) {
        std::string error;
        if (sdk_pacing::Install(fg, error)) {
            sdk_pacing::SetFlipQueue(false);
            if (sdk_pacing::Register(context, generation, device, error)) return 1;
        }
        std::fprintf(stderr, "Series pacing: %s\n", error.c_str());
        // A GUI launch normally has no stderr. Keep the SDK failure for
        // the calling thread only, so Rust can report it in the LAB log.
        static thread_local char reason[256];
        std::snprintf(reason, sizeof(reason), "%s", error.empty() ? "route_unavailable" : error.c_str());
        lastReason = reason;
        return 0;
    }
    if (op == 2) sdk_pacing::Reset(context, generation);
    if (op == 3) sdk_pacing::Unregister(context, generation);
    if (op == 4) sdk_pacing::BeginGamePresent(context);
    if (op == 5) sdk_pacing::EndGamePresent();
    if (op == 6) sdk_pacing::SleepBeforeInput(true);
    return 1;
}

extern "C" __declspec(dllexport) int SeriesNativeMfg(HMODULE fg, HMODULE ll) noexcept {
    try {
        if (!fg || !ll) return 0;
        // Use the GPU's existing XeFG model. Only request the two extra images.
        static xess_host_unlock::Unlock unlock(fg, ll, 2, true);
        if (unlock.Applied().empty()) return 0;
        // Install once while loading the verified runtime. Register still
        // checks the actual presenter, device and generation at creation.
        std::string failure;
        return sdk_pacing::Install(fg, failure) ? 2 : 1;
    } catch (const std::exception& e) {
        std::fprintf(stderr, "Series native MFG: %s\n", e.what());
        return 0;
    } catch (...) {
        return 0;
    }
}
