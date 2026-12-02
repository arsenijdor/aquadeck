#pragma once

#include <stdint.h>

// Типи винесено з .ino: Arduino-препроцесор вставляє прототипи функцій
// вище за визначення структур, і типи, оголошені в скетчі, в них не видно.

struct Bubble {
  bool  on;
  float x, y;
  float vy;
  float r;
  float amp;
  float ph;
};

struct Weed {
  int16_t x;
  int16_t h;
  float   ph;
  float   amp;
};
