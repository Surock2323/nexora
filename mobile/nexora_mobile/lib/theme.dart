import 'package:flutter/material.dart';

const Color nexoraBlue = Color(0xFF2B2BFF);
const Color nexoraViolet = Color(0xFF8B3DFF);

const LinearGradient nexoraGradient = LinearGradient(
  begin: Alignment.topLeft,
  end: Alignment.bottomRight,
  colors: [nexoraBlue, nexoraViolet],
);

ThemeData buildTheme(Brightness b) {
  final dark = b == Brightness.dark;
  final scheme = ColorScheme.fromSeed(seedColor: const Color(0xFF6A35FF), brightness: b);
  return ThemeData(
    useMaterial3: true,
    colorScheme: scheme,
    scaffoldBackgroundColor: dark ? const Color(0xFF07070B) : const Color(0xFFF4F4F9),
    appBarTheme: AppBarTheme(
      backgroundColor: Colors.transparent,
      elevation: 0,
      foregroundColor: dark ? Colors.white : const Color(0xFF14141C),
    ),
    navigationBarTheme: NavigationBarThemeData(
      backgroundColor: dark ? const Color(0xFF0D0D14) : Colors.white,
      indicatorColor: const Color(0xFF6A35FF).withOpacity(0.3),
    ),
  );
}
