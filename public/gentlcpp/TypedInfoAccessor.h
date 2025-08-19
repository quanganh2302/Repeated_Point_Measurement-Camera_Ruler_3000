// Copyright 2023-2024 SICK AG. All rights reserved.
#pragma once

#include "gentlcpp/CApi.h"

#include <functional>
#include <type_traits>

namespace gentlcpp {

/**
 * Helper function to get information from GenTL.
 *
 * \tparam T the type of the information to get, e.g., std::string or size_t
 * \param cApi pointer to object wrapping function pointers to GenTL C API
 * \param access lambda wrapping a call to a specific info function in \ref
 *        CApi, e.g., DSGetBufferInfo() or DSGetInfo().
 * \return the value from GenTL
 */
template<typename T>
T getTypedInfo(std::shared_ptr<const CApi> cApi,
               std::function<GenTL::GC_ERROR(GenTL::INFO_DATATYPE* type,
                                             void* value,
                                             size_t* size)> access)
{
  T value;
  size_t size = sizeof(T);
  GenTL::INFO_DATATYPE dataType;
  ThrowIfError(cApi, access(&dataType, &value, &size));
  return value;
}

// Specialized template for string information
template<>
std::string
getTypedInfo(std::shared_ptr<const CApi> cApi,
             std::function<GenTL::GC_ERROR(GenTL::INFO_DATATYPE* type,
                                           void* value,
                                           size_t* size)> access);

/**
 * Helper class to let gentlcpp classes modeling GenTL modules get information
 * from GenTL.
 *
 * Prefer using \ref getTypedInfo() in cases where you have other arguments than
 * handle and command that may change between calls, e.g., GCGetPortURLInfo()
 * which needs an URL index. Similarly, prefer using \ref getTypedInfo() if a
 * command is not needed, e.g., DevGetDataStreamID().
 */
class TypedInfoAccessor
{
public:
  /**
   * \param cApi pointer to object wrapping function pointers to GenTL C API
   * \param access lambda wrapping a call to a specific info function in \ref
   *        CApi, e.g., DSGetBufferInfo() or DSGetInfo().
   */
  TypedInfoAccessor(std::shared_ptr<const CApi> cApi,
                    std::function<GenTL::GC_ERROR(int32_t command,
                                                  GenTL::INFO_DATATYPE* type,
                                                  void* value,
                                                  size_t* size)> access)
    : mCApi(std::move(cApi))
    , mAccess(std::move(access))
  {
  }

  /**
   * \tparam T the type of the information to get, e.g., std::string or size_t
   * \param command command specifying which information object to get
   * \return the value from GenTL
   * \note The template type must match the information object specified with
   *       command.
   */
  template<typename T>
  T getInfo(int32_t command) const
  {
    return getTypedInfo<T>(
      mCApi,
      [this, command](GenTL::INFO_DATATYPE* type, void* value, size_t* size) {
        return mAccess(command, type, value, size);
      });
  }

private:
  std::shared_ptr<const CApi> mCApi;
  std::function<GenTL::GC_ERROR(int32_t, GenTL::INFO_DATATYPE*, void*, size_t*)>
    mAccess;
};

}
