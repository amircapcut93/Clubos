import { Haptics, ImpactStyle, NotificationType } from '@capacitor/haptics';

export async function hapticTap() {
  try {
    await Haptics.impact({ style: ImpactStyle.Light });
  } catch {
    // Web browser fallback: ignore
  }
}

export async function hapticMedium() {
  try {
    await Haptics.impact({ style: ImpactStyle.Medium });
  } catch {}
}

export async function hapticSuccess() {
  try {
    await Haptics.notification({ type: NotificationType.Success });
  } catch {}
}

export async function hapticError() {
  try {
    await Haptics.notification({ type: NotificationType.Error });
  } catch {}
}
