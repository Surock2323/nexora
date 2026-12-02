import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import '../state/app_state.dart';
import '../state/models.dart';

class PanelScreen extends StatefulWidget {
  const PanelScreen({super.key});

  @override
  State<PanelScreen> createState() => _PanelScreenState();
}

class _PanelScreenState extends State<PanelScreen> {
  int _page = 0;

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: AppState.i,
      builder: (context, _) {
        final s = AppState.i;
        if (s.panels.isEmpty) {
          return const Center(
            child: Padding(
              padding: EdgeInsets.all(28),
              child: Text(
                'На компьютере пока нет панелей.\nСоздайте действия и панель в NEXORA на ПК (разделы «Действия» и «Панели») и нажмите «Сохранить и отправить на телефон».',
                textAlign: TextAlign.center,
              ),
            ),
          );
        }
        final panel = s.panels[s.activePanel.clamp(0, s.panels.length - 1).toInt()];
        return Column(children: [
          if (s.panels.length > 1)
            SizedBox(
              height: 48,
              child: ListView(
                scrollDirection: Axis.horizontal,
                padding: const EdgeInsets.symmetric(horizontal: 12),
                children: [
                  for (var i = 0; i < s.panels.length; i++)
                    Padding(
                      padding: const EdgeInsets.only(right: 8),
                      child: ChoiceChip(
                        label: Text(s.panels[i].name),
                        selected: i == s.activePanel,
                        onSelected: (_) {
                          setState(() => _page = 0);
                          s.setActivePanel(i);
                        },
                      ),
                    ),
                ],
              ),
            ),
          Expanded(
            child: PageView.builder(
              key: ValueKey(panel.id),
              itemCount: panel.pages.length,
              onPageChanged: (p) => setState(() => _page = p),
              itemBuilder: (context, p) => _PageGrid(panel: panel, page: panel.pages[p]),
            ),
          ),
          if (panel.pages.length > 1)
            Padding(
              padding: const EdgeInsets.only(bottom: 10),
              child: Row(mainAxisAlignment: MainAxisAlignment.center, children: [
                for (var i = 0; i < panel.pages.length; i++)
                  Container(
                    width: 8,
                    height: 8,
                    margin: const EdgeInsets.symmetric(horizontal: 3),
                    decoration: BoxDecoration(
                      shape: BoxShape.circle,
                      color: i == _page ? const Color(0xFF8B3DFF) : Colors.white24,
                    ),
                  ),
              ]),
            ),
        ]);
      },
    );
  }
}

class _PageGrid extends StatelessWidget {
  const _PageGrid({required this.panel, required this.page});
  final PanelModel panel;
  final PanelPageModel page;

  @override
  Widget build(BuildContext context) {
    return LayoutBuilder(builder: (context, c) {
      const pad = 12.0;
      final w = (c.maxWidth - pad * 2) / panel.columns;
      final h = (c.maxHeight - pad * 2) / panel.rows;
      return Padding(
        padding: const EdgeInsets.all(pad),
        child: GridView.count(
          crossAxisCount: panel.columns,
          childAspectRatio: w / h,
          physics: const NeverScrollableScrollPhysics(),
          children: [
            for (var i = 0; i < panel.columns * panel.rows; i++) _cell(context, page.cellAt(i)),
          ],
        ),
      );
    });
  }

  Widget _cell(BuildContext context, PanelCellModel? cell) {
    if (cell == null) {
      return Container(
        margin: const EdgeInsets.all(5),
        decoration: BoxDecoration(borderRadius: BorderRadius.circular(18), border: Border.all(color: Colors.white12)),
      );
    }
    final color = colorFromHex(cell.color);
    return Padding(
      padding: const EdgeInsets.all(5),
      child: Material(
        color: color.withOpacity(0.28),
        borderRadius: BorderRadius.circular(18),
        child: InkWell(
          borderRadius: BorderRadius.circular(18),
          onTap: () {
            HapticFeedback.lightImpact();
            AppState.i.send('ActionRun', {'actionId': cell.actionId});
          },
          child: Stack(children: [
            Center(
              child: Column(mainAxisSize: MainAxisSize.min, children: [
                Text(emojiFor(cell.icon), style: const TextStyle(fontSize: 34)),
                const SizedBox(height: 6),
                Padding(
                  padding: const EdgeInsets.symmetric(horizontal: 6),
                  child: Text(cell.label, textAlign: TextAlign.center, maxLines: 2, overflow: TextOverflow.ellipsis,
                      style: const TextStyle(fontWeight: FontWeight.w600)),
                ),
              ]),
            ),
            if (cell.confirm)
              const Positioned(top: 6, right: 8, child: Text('⚠', style: TextStyle(color: Color(0xFFFFB347)))),
          ]),
        ),
      ),
    );
  }
}
