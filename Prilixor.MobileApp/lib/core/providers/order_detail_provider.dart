import 'package:flutter/material.dart';
import 'package:dio/dio.dart';
import '../api/api_client.dart';
import '../models/order_model.dart';
import '../models/order_action_model.dart';
import '../models/order_image_request_model.dart';
import '../utils/platform_file_payload.dart';
import '../utils/user_friendly_error.dart';

class OrderDetailProvider extends ChangeNotifier {
  final ApiClient _apiClient = ApiClient();

  OrderModel? _currentOrder;
  OrderModel? get currentOrder => _currentOrder;

  bool _isLoading = false;
  bool get isLoading => _isLoading;

  String? _errorMessage;
  String? get errorMessage => _errorMessage;

  // Quotes
  ExtensionQuoteModel? _extensionQuote;
  ExtensionQuoteModel? get extensionQuote => _extensionQuote;

  BuyoutQuoteModel? _buyoutQuote;
  BuyoutQuoteModel? get buyoutQuote => _buyoutQuote;

  bool _isActionLoading = false;
  bool get isActionLoading => _isActionLoading;

  bool _imageRequestLoading = false;
  bool get imageRequestLoading => _imageRequestLoading;

  /// Open photo requests keyed by order line item id.
  final Map<String, OrderImageRequestModel> _imageRequestsByOrderId = {};
  final Map<String, List<CustomerExtensionModel>> _extensionsByOrderId = {};

  List<CustomerExtensionModel> extensionsFor(String orderId) =>
      _extensionsByOrderId[orderId] ?? const [];
  Map<String, OrderImageRequestModel> get imageRequestsByOrderId =>
      Map.unmodifiable(_imageRequestsByOrderId);

  OrderImageRequestModel? imageRequestFor(String orderId) =>
      _imageRequestsByOrderId[orderId];

  /// Legacy single-item accessor (selected line).
  OrderImageRequestModel? get imageRequest =>
      _currentOrder == null ? null : _imageRequestsByOrderId[_currentOrder!.id];

  List<OrderImageModel> get orderImages => imageRequest?.images ?? const [];

  List<PrescriptionFileModel> _prescriptionFiles = [];
  List<PrescriptionFileModel> get prescriptionFiles => List.unmodifiable(_prescriptionFiles);
  String? _prescriptionOrderId;
  bool prescriptionsReadyFor(String orderId) => _prescriptionOrderId == orderId;
  String? _prescriptionUploadError;
  String? get prescriptionUploadError => _prescriptionUploadError;
  bool _prescriptionLoading = false;
  bool get prescriptionLoading => _prescriptionLoading;

  /// Bumps on every detail fetch so a slower response for a previous line
  /// cannot overwrite the order the user is looking at now.
  int _detailEpoch = 0;
  int _groupImageEpoch = 0;

  Future<void> fetchOrderDetail(String orderId, {bool silent = false}) async {
    final epoch = ++_detailEpoch;
    final switching = _currentOrder?.id != orderId;
    final showLoading = _currentOrder == null || (!silent && switching);
    if (switching) {
      _prescriptionFiles = [];
      _prescriptionOrderId = null;
      _errorMessage = null;
    }
    if (showLoading) {
      _isLoading = true;
      _errorMessage = null;
      notifyListeners();
    }

    try {
      final response = await _apiClient.dio.get(
        '/customers/me/orders/$orderId',
        queryParameters: {'_': DateTime.now().millisecondsSinceEpoch},
        options: Options(
          headers: const {
            'Cache-Control': 'no-cache',
            'Pragma': 'no-cache',
          },
        ),
      );
      if (epoch != _detailEpoch) return;
      if (response.statusCode == 200) {
        _currentOrder = OrderModel.fromJson(response.data);
        notifyListeners();
        await fetchImageRequest(orderId, silent: true);
        if (epoch != _detailEpoch) return;
        await fetchPrescriptions(orderId, silent: true);
      }
    } on DioException catch (e) {
      if (epoch != _detailEpoch) return;
      if (e.type == DioExceptionType.cancel ||
          e.type == DioExceptionType.connectionTimeout ||
          e.type == DioExceptionType.receiveTimeout ||
          e.type == DioExceptionType.sendTimeout) {
        return;
      }
      if (!silent || _currentOrder == null) {
        _errorMessage = 'Failed to load order: ${e.message}';
      }
    } catch (e) {
      if (epoch != _detailEpoch) return;
      if (!silent || _currentOrder == null) {
        _errorMessage = 'An unexpected error occurred.';
      }
    } finally {
      if (epoch == _detailEpoch) {
        if (showLoading) {
          _isLoading = false;
        }
        notifyListeners();
      }
    }
  }

  Future<void> fetchGroupImageRequests(
    List<String> orderIds, {
    bool silent = false,
  }) async {
    final epoch = ++_groupImageEpoch;
    final ids = orderIds.where((id) => id.isNotEmpty).toSet().toList();
    if (ids.isEmpty) {
      if (epoch != _groupImageEpoch) return;
      _imageRequestsByOrderId.clear();
      notifyListeners();
      return;
    }
    if (!silent) {
      _imageRequestLoading = true;
      notifyListeners();
    }
    try {
      await Future.wait(ids.map((id) => fetchImageRequest(id, silent: true)));
      if (epoch != _groupImageEpoch) return;
      _imageRequestsByOrderId.removeWhere((key, _) => !ids.contains(key));
    } finally {
      if (epoch == _groupImageEpoch) {
        if (!silent) {
          _imageRequestLoading = false;
        }
        notifyListeners();
      }
    }
  }

  Future<OrderImageRequestModel?> fetchImageRequest(
    String orderId, {
    bool silent = false,
  }) async {
    if (orderId.isEmpty) return null;
    if (!silent) {
      _imageRequestLoading = true;
      notifyListeners();
    }
    try {
      final response =
          await _apiClient.dio.get('/customers/me/orders/$orderId/image-request');
      final data = response.data;
      if (data is Map) {
        _imageRequestsByOrderId[orderId] =
            OrderImageRequestModel.fromJson(Map<String, dynamic>.from(data));
      } else {
        _imageRequestsByOrderId.remove(orderId);
      }
    } on DioException catch (_) {
      _imageRequestsByOrderId.remove(orderId);
    } catch (_) {
      _imageRequestsByOrderId.remove(orderId);
    } finally {
      if (!silent) {
        _imageRequestLoading = false;
        notifyListeners();
      }
    }
    return _imageRequestsByOrderId[orderId];
  }

  Future<bool> createImageRequest(String orderId) async {
    final result = await createImageRequests([orderId]);
    return result.succeeded > 0;
  }

  Future<({int succeeded, int failed})> createImageRequests(
    List<String> orderIds,
  ) async {
    _isActionLoading = true;
    _errorMessage = null;
    notifyListeners();
    var succeeded = 0;
    var failed = 0;
    try {
      for (final orderId in orderIds) {
        try {
          final response = await _apiClient.dio.post(
            '/customers/me/orders/$orderId/image-request',
            data: <String, dynamic>{},
            options: Options(contentType: Headers.jsonContentType),
          );
          if (response.statusCode == 200 && response.data is Map) {
            _imageRequestsByOrderId[orderId] = OrderImageRequestModel.fromJson(
              Map<String, dynamic>.from(response.data as Map),
            );
            succeeded++;
          } else {
            failed++;
          }
        } catch (_) {
          failed++;
        }
      }
      if (succeeded == 0 && failed > 0) {
        _errorMessage = 'Failed to request photos.';
      }
    } finally {
      _isActionLoading = false;
      notifyListeners();
    }
    return (succeeded: succeeded, failed: failed);
  }

  Future<bool> selectImageOption(String orderId, String optionId) async {
    if (orderId.isEmpty || optionId.isEmpty) return false;
    _isActionLoading = true;
    _errorMessage = null;
    notifyListeners();
    try {
      final response = await _apiClient.dio.patch(
        '/customers/me/orders/$orderId/image-request/selection',
        data: {'optionId': optionId},
        options: Options(contentType: Headers.jsonContentType),
      );
      if (response.statusCode == 200 && response.data is Map) {
        _imageRequestsByOrderId[orderId] = OrderImageRequestModel.fromJson(
          Map<String, dynamic>.from(response.data as Map),
        );
        return true;
      }
      _errorMessage = 'Failed to select option.';
      return false;
    } on DioException catch (e) {
      final data = e.response?.data;
      if (data is Map) {
        _errorMessage = (data['detail'] ?? data['title'] ?? 'Failed to select option.').toString();
      } else {
        _errorMessage = 'Failed to select option.';
      }
      return false;
    } catch (_) {
      _errorMessage = 'Failed to select option.';
      return false;
    } finally {
      _isActionLoading = false;
      notifyListeners();
    }
  }

  Future<bool> cancelOrder(String orderId) async {
    _isActionLoading = true;
    notifyListeners();
    bool success = false;
    try {
      final response = await _apiClient.dio.patch(
        '/customers/me/orders/$orderId/cancel',
        data: <String, dynamic>{},
        options: Options(contentType: Headers.jsonContentType),
      );
      if (response.statusCode == 200) {
        success = true;
        await fetchOrderDetail(orderId);
      }
    } catch (e) {
      _errorMessage = 'Failed to cancel order.';
    } finally {
      _isActionLoading = false;
      notifyListeners();
    }
    return success;
  }

  int _extensionQuoteRequest = 0;

  Future<void> quoteExtension(String orderId, int days) async {
    final requestId = ++_extensionQuoteRequest;
    _errorMessage = null;
    // Keep the current quote on screen while the next day count is priced.
    if (_extensionQuote == null) {
      _isActionLoading = true;
      notifyListeners();
    }

    try {
      final response = await _apiClient.dio.post(
        '/customers/me/orders/$orderId/extensions/quote',
        data: {'additionalDays': days},
      );
      if (requestId != _extensionQuoteRequest) return;
      if (response.statusCode == 200) {
        _extensionQuote = ExtensionQuoteModel.fromJson(response.data);
      }
    } catch (e) {
      if (requestId != _extensionQuoteRequest) return;
      _errorMessage = 'Failed to quote extension.';
    } finally {
      if (requestId == _extensionQuoteRequest) {
        _isActionLoading = false;
        notifyListeners();
      }
    }
  }

  Future<void> fetchExtensionHistory(List<String> orderIds) async {
    if (orderIds.isEmpty) return;
    await Future.wait(orderIds.map((id) async {
      try {
        final response = await _apiClient.dio.get('/customers/me/orders/$id/extensions');
        if (response.statusCode == 200 && response.data is List) {
          _extensionsByOrderId[id] = (response.data as List)
              .whereType<Map>()
              .map((e) => CustomerExtensionModel.fromJson(Map<String, dynamic>.from(e)))
              .toList();
        }
      } catch (_) {}
    }));
    notifyListeners();
  }

  Future<ExtensionPaymentSession?> startExtensionPayment(String orderId, String extensionId) async {
    _errorMessage = null;
    try {
      final response = await _apiClient.dio.post(
        '/customers/me/orders/$orderId/extensions/$extensionId/pay',
        data: <String, dynamic>{},
      );
      if (response.statusCode == 200 && response.data is Map) {
        return ExtensionPaymentSession.fromJson(Map<String, dynamic>.from(response.data as Map));
      }
    } catch (e) {
      _errorMessage = 'Unable to start the extension payment.';
    }
    notifyListeners();
    return null;
  }

  Future<bool> verifyExtensionPayment({
    required String orderId,
    required String extensionId,
    required String checkoutSessionId,
    required String razorpayOrderId,
    required String razorpayPaymentId,
    required String razorpaySignature,
  }) async {
    _errorMessage = null;
    try {
      final response = await _apiClient.dio.post(
        '/customers/me/orders/$orderId/extensions/$extensionId/verify',
        data: {
          'checkoutSessionId': checkoutSessionId,
          'razorpayOrderId': razorpayOrderId,
          'razorpayPaymentId': razorpayPaymentId,
          'razorpaySignature': razorpaySignature,
        },
      );
      if (response.statusCode == 200) {
        await fetchOrderDetail(orderId, silent: true);
        await fetchExtensionHistory([orderId]);
        return true;
      }
    } catch (e) {
      _errorMessage = 'Payment verification failed. If money was taken, refresh this order before paying again.';
    }
    notifyListeners();
    return false;
  }

  Future<bool> processExtension(String orderId, int days) async {
    _isActionLoading = true;
    notifyListeners();
    bool success = false;
    try {
      final response = await _apiClient.dio.post(
        '/customers/me/orders/$orderId/extensions',
        data: {'additionalDays': days},
      );
      if (response.statusCode == 200 || response.statusCode == 204) {
        success = true;
        await fetchOrderDetail(orderId);
        await fetchExtensionHistory([orderId]);
      }
    } catch (e) {
      _errorMessage = 'Failed to process extension.';
    } finally {
      _isActionLoading = false;
      _extensionQuote = null; // Clear quote
      notifyListeners();
    }
    return success;
  }

  Future<void> quoteBuyout(String orderId) async {
    _isActionLoading = true;
    _errorMessage = null;
    notifyListeners();

    try {
      final response = await _apiClient.dio.post('/customers/me/orders/$orderId/buyouts/quote', data: {});
      if (response.statusCode == 200) {
        _buyoutQuote = BuyoutQuoteModel.fromJson(response.data);
      }
    } catch (e) {
      _errorMessage = 'Failed to quote buyout.';
      _buyoutQuote = null;
    } finally {
      _isActionLoading = false;
      notifyListeners();
    }
  }

  Future<bool> processBuyout(String orderId) async {
    _isActionLoading = true;
    notifyListeners();
    bool success = false;
    try {
      final response = await _apiClient.dio.post('/customers/me/orders/$orderId/buyouts', data: {});
      if (response.statusCode == 200 || response.statusCode == 204) {
        success = true;
        await fetchOrderDetail(orderId);
      }
    } catch (e) {
      _errorMessage = 'Failed to process buyout.';
    } finally {
      _isActionLoading = false;
      _buyoutQuote = null; // Clear quote
      notifyListeners();
    }
    return success;
  }

  void clearQuotes() {
    _extensionQuote = null;
    _buyoutQuote = null;
    notifyListeners();
  }

  Future<void> fetchPrescriptions(String orderId, {bool silent = false}) async {
    final epoch = _detailEpoch;
    if (!silent) {
      _prescriptionLoading = true;
      notifyListeners();
    }
    List<PrescriptionFileModel>? next;
    var failed = false;
    try {
      final response = await _apiClient.dio.get('/customers/me/orders/$orderId/prescriptions');
      final data = response.data;
      if (data is List) {
        next = data
            .whereType<Map>()
            .map((e) => PrescriptionFileModel.fromJson(Map<String, dynamic>.from(e)))
            .toList();
      } else {
        next = [];
      }
    } catch (_) {
      failed = true;
    } finally {
      if (epoch == _detailEpoch) {
        if (next != null) {
          _prescriptionFiles = next;
          _prescriptionOrderId = orderId;
        } else if (failed) {
          if (!silent) _prescriptionFiles = [];
          _prescriptionOrderId = orderId;
        }
        if (!silent) _prescriptionLoading = false;
        notifyListeners();
      }
    }
  }

  Future<bool> uploadPrescription({
    required String orderId,
    required String fileName,
    String? path,
    List<int>? bytes,
    bool acceptedPrescriptionLegal = false,
  }) async {
    _prescriptionUploadError = null;
    try {
      final multipart = await multipartFromPickedFile(
        fileName: fileName,
        path: path,
        bytes: bytes,
      );
      if (multipart == null) {
        _prescriptionUploadError = 'Could not read that file. Try another image or PDF.';
        return false;
      }
      final form = FormData.fromMap({
        'file': multipart,
        'acceptedPrescriptionLegal': acceptedPrescriptionLegal ? 'true' : 'false',
        'uploadSource': 'order_detail',
        'sourceSurface': 'customer_mobile',
      });
      final response = await _apiClient.dio.post(
        '/customers/me/orders/$orderId/prescriptions',
        data: form,
      );
      if (response.statusCode == 200) {
        await fetchPrescriptions(orderId, silent: true);
        return true;
      }
      _prescriptionUploadError = 'Unable to upload prescription.';
    } on DioException catch (e) {
      _prescriptionUploadError = userFriendlyDioMessage(
        e.response?.data,
        e.message,
        'Unable to upload prescription.',
      );
    } catch (_) {
      _prescriptionUploadError = 'Unable to upload prescription.';
    }
    return false;
  }

  Future<bool> deletePrescription(String orderId, String fileId) async {
    try {
      final response = await _apiClient.dio.delete(
        '/customers/me/orders/$orderId/prescriptions/$fileId',
      );
      if (response.statusCode == 200 || response.statusCode == 204) {
        await fetchPrescriptions(orderId, silent: true);
        return true;
      }
    } catch (_) {}
    return false;
  }
}
