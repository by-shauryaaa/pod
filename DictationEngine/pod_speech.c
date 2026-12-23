/* A shared library needs one source file. Everything else comes from transcribe.cpp through pod-speech.def. */
__declspec(dllexport) int pod_speech_api(void) { return 1; }
