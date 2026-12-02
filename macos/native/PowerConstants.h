#ifndef SHIXU_POWER_CONSTANTS_H
#define SHIXU_POWER_CONSTANTS_H
#include <stdint.h>
#include <IOKit/IOMessage.h>
static inline uint32_t shixuCanSystemSleep(void) { return kIOMessageCanSystemSleep; }
static inline uint32_t shixuSystemWillSleep(void) { return kIOMessageSystemWillSleep; }
#endif
