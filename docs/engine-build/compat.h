/* Newer Windows SDK names that this MinGW release does not have yet. */
#ifndef JARVIS_COMPAT_H
#define JARVIS_COMPAT_H
#ifndef THREAD_POWER_THROTTLING_CURRENT_VERSION
#define THREAD_POWER_THROTTLING_CURRENT_VERSION 1
#define THREAD_POWER_THROTTLING_EXECUTION_SPEED 0x1
typedef struct { unsigned long Version, ControlMask, StateMask; } THREAD_POWER_THROTTLING_STATE;
#endif
#endif
